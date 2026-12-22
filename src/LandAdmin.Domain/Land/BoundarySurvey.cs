using LandAdmin.Domain.Common;

namespace LandAdmin.Domain.Land;

public enum SurveyMethod
{
    /// <summary>The phone's own GPS, good to a few metres.</summary>
    PhoneGps = 1,

    /// <summary>An external survey receiver using real-time corrections, good to a couple of centimetres.</summary>
    RtkReceiver = 2,

    /// <summary>The practice receiver built into development versions of the app. Never title-grade.</summary>
    Practice = 3,
}

public enum SurveyGrade { Indicative = 1, TitleGrade = 2 }

public enum SurveyStatus { Submitted = 1, Signed = 2, Returned = 3, Superseded = 4 }

/// <summary>The NMEA GGA quality of a position. Phone positions are Autonomous.</summary>
public enum FixQuality { None = 0, Autonomous = 1, Differential = 2, RtkFixed = 4, RtkFloat = 5 }

/// <summary>One observed corner beacon: the mean of several readings.</summary>
public sealed record SurveyPoint
{
    public int Sequence { get; init; }
    public string Label { get; init; } = "";

    /// <summary>WGS 84 (EPSG:4326) degrees.</summary>
    public double Latitude { get; init; }
    public double Longitude { get; init; }

    /// <summary>Height of the ground above the ellipsoid, in metres, when the device reports it.</summary>
    public double? EllipsoidHeight { get; init; }

    /// <summary>One-sigma horizontal accuracy in metres.</summary>
    public double HorizontalAccuracy { get; init; }
    public FixQuality Fix { get; init; }
    public int Satellites { get; init; }
    public double? Hdop { get; init; }

    /// <summary>Oldest correction used, in seconds.</summary>
    public double? CorrectionAge { get; init; }
    public int Readings { get; init; }
    public DateTimeOffset ObservedAt { get; init; }

    public GeoPoint Position => new(Latitude, Longitude, EllipsoidHeight ?? 0);
}

/// <summary>A measured boundary of one land unit. The readings never change after they are submitted.</summary>
public sealed class BoundarySurvey : Entity, ITenantOwned
{
    private readonly List<SurveyPoint> _points = [];

    private BoundarySurvey() { }

    /// <param name="id">Chosen on the device, so sending the same survey twice over a bad network stores it once.</param>
    public BoundarySurvey(Guid id, Guid tenantId, Guid landUnitId, Guid capturedByUserId, SurveyMethod method,
        string? receiver, string? correctionSource, double? antennaHeight, IEnumerable<SurveyPoint> points, SurveyPoint? closingCheck)
    {
        Id = id;
        TenantId = tenantId;
        LandUnitId = landUnitId;
        CapturedByUserId = capturedByUserId;
        Method = method;
        Receiver = receiver;
        CorrectionSource = correctionSource;
        AntennaHeight = antennaHeight;
        _points.AddRange(points);

        var figure = new BoundaryFigure(_points.Select(p => p.Position).ToList());
        SquareMetres = figure.SquareMetres;
        PerimeterMetres = figure.PerimeterMetres;
        AreaUncertainty = figure.AreaUncertainty(_points.Select(p => p.HorizontalAccuracy).ToList());
        Misclosure = closingCheck is null ? null : figure.DistanceFromStart(closingCheck.Position);
        ClosingFix = closingCheck?.Fix;
        ClosingAccuracy = closingCheck?.HorizontalAccuracy;
        (SouthLatitude, NorthLatitude) = (_points.Min(p => p.Latitude), _points.Max(p => p.Latitude));
        (WestLongitude, EastLongitude) = (_points.Min(p => p.Longitude), _points.Max(p => p.Longitude));
        Grade = TitleGradeRules.Shortfalls(this).Count == 0 ? SurveyGrade.TitleGrade : SurveyGrade.Indicative;
    }

    public Guid TenantId { get; private set; }
    public Guid LandUnitId { get; private set; }
    public Guid CapturedByUserId { get; private set; }
    public SurveyMethod Method { get; private set; }
    public SurveyGrade Grade { get; private set; }
    public SurveyStatus Status { get; private set; } = SurveyStatus.Submitted;
    public string? Receiver { get; private set; }
    public string? CorrectionSource { get; private set; }
    public double? AntennaHeight { get; private set; }

    public double SquareMetres { get; private set; }
    public double PerimeterMetres { get; private set; }

    /// <summary>Plus or minus, in square metres, at 95% confidence.</summary>
    public double AreaUncertainty { get; private set; }

    /// <summary>Metres between the first beacon and the same beacon measured again at the end.</summary>
    public double? Misclosure { get; private set; }
    public FixQuality? ClosingFix { get; private set; }
    public double? ClosingAccuracy { get; private set; }

    // The box around the boundary, for finding neighbours quickly.
    public double SouthLatitude { get; private set; }
    public double NorthLatitude { get; private set; }
    public double WestLongitude { get; private set; }
    public double EastLongitude { get; private set; }

    public Guid? DecidedByUserId { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? SurveyorName { get; private set; }
    public string? SurveyorLicence { get; private set; }
    public string? Remarks { get; private set; }

    public IReadOnlyList<SurveyPoint> Points => _points;

    public void Sign(Guid userId, string surveyorName, string licence, string? remarks, DateTimeOffset at)
    {
        if (Status != SurveyStatus.Submitted) throw new InvalidOperationException("Only a submitted survey can be signed.");
        if (Grade != SurveyGrade.TitleGrade) throw new InvalidOperationException("Only a title-grade survey can be signed.");
        Status = SurveyStatus.Signed;
        (DecidedByUserId, SurveyorName, SurveyorLicence, Remarks, DecidedAt) = (userId, surveyorName, licence, remarks, at);
    }

    public void Return(Guid userId, string remarks, DateTimeOffset at)
    {
        if (Status != SurveyStatus.Submitted) throw new InvalidOperationException("Only a submitted survey can be returned.");
        Status = SurveyStatus.Returned;
        (DecidedByUserId, Remarks, DecidedAt) = (userId, remarks, at);
    }

    public void Supersede()
    {
        if (Status == SurveyStatus.Signed) Status = SurveyStatus.Superseded;
    }
}
