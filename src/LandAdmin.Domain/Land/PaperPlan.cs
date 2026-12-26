using LandAdmin.Domain.Common;

namespace LandAdmin.Domain.Land;

public enum PlanMethod
{
    /// <summary>The corner coordinates listed on the plan.</summary>
    Coordinates = 1,

    /// <summary>The bearing and distance written along each side.</summary>
    BearingsAndDistances = 2,

    /// <summary>Corners marked on the scan itself.</summary>
    Traced = 3,
}

public sealed record PlanCorner(int Sequence, string Label, double Easting, double Northing)
{
    public PlanePoint Position => new(Easting, Northing);
}

/// <summary>The boundary worked out from a paper plan.</summary>
/// <param name="Misclosure">Metres by which the stated bearings and distances fail to close.</param>
/// <param name="FitError">Metres by which the control points on the scan fail to fit.</param>
/// <param name="Notes">Things to check against the paper, found while working it out.</param>
public sealed record PlanFigure(
    PlanMethod Method, PlanGrid Grid, IReadOnlyList<PlanCorner> Corners, double? Misclosure, double? Precision, double? FitError, IReadOnlyList<string> Notes);

/// <summary>What is printed in a plan's title block.</summary>
public sealed record PlanTitle(string? PlanNumber, string? SurveyorName, DateOnly? SurveyedOn, double? StatedSquareMetres);

/// <summary>
/// An existing paper survey plan brought into the app: the scan, and the boundary read from it. It can be corrected
/// until it is adopted as the land's boundary. It never counts as a title-grade survey.
/// </summary>
public sealed class PaperPlan : Entity, ITenantOwned
{
    private readonly List<PlanCorner> _corners = [];

    private PaperPlan() { }

    public PaperPlan(Guid tenantId, Guid landUnitId, Guid fileId, Guid importedByUserId, PlanTitle title)
    {
        TenantId = tenantId;
        LandUnitId = landUnitId;
        FileId = fileId;
        ImportedByUserId = importedByUserId;
        Describe(title);
    }

    public Guid TenantId { get; private set; }
    public Guid LandUnitId { get; private set; }
    public Guid FileId { get; private set; }
    public Guid ImportedByUserId { get; private set; }

    public string? PlanNumber { get; private set; }
    public string? SurveyorName { get; private set; }
    public DateOnly? SurveyedOn { get; private set; }

    /// <summary>The area printed on the plan, to compare with the one worked out.</summary>
    public double? StatedSquareMetres { get; private set; }

    public PlanMethod? Method { get; private set; }
    public PlanGrid? Grid { get; private set; }

    /// <summary>What was typed or traced, exactly as entered, so that it can be opened and corrected again.</summary>
    public string? Entry { get; private set; }
    public double? SquareMetres { get; private set; }
    public double? PerimeterMetres { get; private set; }
    public double? Misclosure { get; private set; }
    public double? Precision { get; private set; }
    public double? FitError { get; private set; }

    /// <summary>One per line.</summary>
    public string? Notes { get; private set; }

    public DateTimeOffset? AdoptedAt { get; private set; }
    public Guid? AdoptedByUserId { get; private set; }

    /// <summary>Makes a correction and an adoption at the same moment collide.</summary>
    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyList<PlanCorner> Corners => _corners;
    public bool IsAdopted => AdoptedAt is not null;
    public bool IsDigitized => Method is not null;

    public void Describe(PlanTitle title)
    {
        RequireOpen();
        (PlanNumber, SurveyorName, SurveyedOn, StatedSquareMetres) = (title.PlanNumber, title.SurveyorName, title.SurveyedOn, title.StatedSquareMetres);
    }

    public void Digitize(PlanFigure figure, string entry)
    {
        RequireOpen();
        var corners = figure.Corners.Select(c => c.Position).ToList();
        (Method, Grid, Entry) = (figure.Method, figure.Grid, entry);
        (Misclosure, Precision, FitError) = (figure.Misclosure, figure.Precision, figure.FitError);
        Notes = figure.Notes.Count == 0 ? null : string.Join('\n', figure.Notes);
        SquareMetres = PlaneFigure.SquareMetres(corners);
        PerimeterMetres = PlaneFigure.PerimeterMetres(corners);
        _corners.Clear();
        _corners.AddRange(figure.Corners);
    }

    public void Adopt(Guid userId, DateTimeOffset at)
    {
        RequireOpen();
        if (PlanRules.Blocker(this) is { } reason) throw new InvalidOperationException(reason);
        (AdoptedByUserId, AdoptedAt) = (userId, at);
    }

    /// <summary>Stops this plan from setting the land's boundary, so that it can be corrected.</summary>
    public void Reopen() => (AdoptedByUserId, AdoptedAt) = (null, null);

    private void RequireOpen()
    {
        if (IsAdopted) throw new InvalidOperationException("Reopen the plan before changing it.");
    }
}

/// <summary>
/// When a digitized plan looks misread. These are working limits to catch typing mistakes, not a quotation of any
/// survey regulation.
/// </summary>
public static class PlanRules
{
    /// <summary>A closing error worse than one in this many is worth checking.</summary>
    public const double GoodPrecision = 1000;

    /// <summary>A closing error worse than one in this many means that something was misread.</summary>
    public const double WorstPrecision = 200;

    /// <summary>How much the worked-out area may differ from the printed one before it is worth checking.</summary>
    public const double AreaDifference = 0.01;

    /// <summary>The control points' miss, against the length of the boundary, before the scan counts as distorted.</summary>
    public const double FitShare = 0.0025;

    /// <summary>Why this plan can't be adopted, or null when it can.</summary>
    public static string? Blocker(PaperPlan p) =>
        !p.IsDigitized ? "Digitize the plan first."
        : p.Precision < WorstPrecision ? $"The sides miss closing by {p.Misclosure:#,0.00} m, so a bearing or distance has been misread. Correct it first."
        : null;

    public static IReadOnlyList<string> Warnings(PaperPlan p)
    {
        var warnings = p.Notes?.Split('\n').ToList() ?? [];
        if (p.Precision < GoodPrecision)
            warnings.Add($"The sides miss closing by {p.Misclosure:#,0.00} m (1 in {p.Precision:#,0}). Check the bearings and distances against the plan.");
        if (p.FitError > FitShare * p.PerimeterMetres)
            warnings.Add($"The control points miss by {p.FitError:#,0.00} m. The scan may be skewed, or a control point is wrong.");
        if (p.StatedSquareMetres is { } stated && p.SquareMetres is { } area && Math.Abs(area - stated) > AreaDifference * stated)
            warnings.Add($"The plan states {stated:#,0.0} m², but this boundary encloses {area:#,0.0} m².");
        return warnings;
    }
}
