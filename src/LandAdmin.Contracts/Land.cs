namespace LandAdmin.Contracts;

/// <summary>A size of plot this ministry or estate allots. The standard one is what "one plot" means unless another is chosen.</summary>
public sealed record PlotSizeDto(Guid Id, string Name, double? WidthFeet, double? DepthFeet, double SquareMetres, bool IsStandard);

/// <summary>Give both sides in feet, or else the area. Without a name, the size itself is the name.</summary>
public sealed record SavePlotSizeRequest(string? Name, double? WidthFeet, double? DepthFeet, double? SquareMetres);

/// <summary>A size on the basis it was allotted: Plot, Acre, Hectare or SquareMetre.</summary>
public sealed record LandSizeDto(double Quantity, string Unit);

public sealed record CreateLandRequest(string Reference, string? Name);

/// <param name="PlotSizeId">Which of the estate's plot sizes to allot. The standard one if left out.</param>
public sealed record CreateAllotmentRequest(string Reference, string? Name, LandSizeDto Size, Guid? PlotSizeId = null);

/// <summary>An entire parcel (Kind WholeLand) or one allotment inside it (Kind Allotment).</summary>
public sealed record LandDto(
    Guid Id, Guid? ParentId, string Kind, string Reference, string Name, string PlotSizeName, double PlotSquareMetres,
    LandSizeDto? AllottedSize, double? AllottedSquareMetres, double? SurveyedSquareMetres, Guid? SignedSurveyId, int AllotmentCount);

/// <summary>A land with its allotments and surveys. The totals are for a whole land.</summary>
public sealed record LandDetailDto(
    LandDto Land, IReadOnlyList<LandDto> Allotments, IReadOnlyList<SurveySummaryDto> Surveys,
    double AllottedSquareMetres, double? RemainingSquareMetres);

public sealed record SurveySummaryDto(
    Guid Id, string Method, string Grade, string Status, double SquareMetres, double AreaUncertainty,
    DateTimeOffset SubmittedAt, string? CapturedByName);

/// <summary>One corner beacon as measured. Latitude and longitude are WGS 84 degrees; lengths are metres.</summary>
public sealed record SurveyPointDto(
    string Label, double Latitude, double Longitude, double? EllipsoidHeight, double HorizontalAccuracy, string Fix,
    int Satellites, double? Hdop, double? CorrectionAge, int Readings, DateTimeOffset ObservedAt);

/// <param name="Id">Made on the phone. Sending the same id again returns the stored survey instead of a copy.</param>
/// <param name="ClosingCheck">The first beacon measured again at the end.</param>
public sealed record SubmitSurveyRequest(
    Guid Id, string Method, string? Receiver, string? CorrectionSource, double? AntennaHeight,
    IReadOnlyList<SurveyPointDto> Points, SurveyPointDto? ClosingCheck);

public sealed record SurveySideDto(string From, string To, double Metres, double GridBearing);
public sealed record SurveyCoordinateDto(SurveyPointDto Point, double Easting, double Northing);

/// <summary>A survey with the figures the server worked out from its points.</summary>
/// <param name="Shortfalls">Why it is not title-grade. Empty when it is.</param>
/// <param name="Conflicts">Clashes with other signed boundaries. These block signing.</param>
public sealed record SurveyDto(
    Guid Id, Guid LandId, string LandReference, string Method, string Grade, string Status, string? Receiver, string? CorrectionSource,
    double? AntennaHeight, double SquareMetres, double AreaUncertainty, double PerimeterMetres, double? Misclosure, string UtmZone,
    IReadOnlyList<SurveyCoordinateDto> Points, IReadOnlyList<SurveySideDto> Sides,
    IReadOnlyList<string> Shortfalls, IReadOnlyList<string> Conflicts,
    DateTimeOffset SubmittedAt, string? CapturedByName, string? SurveyorName, string? SurveyorLicence, DateTimeOffset? DecidedAt, string? Remarks);

/// <param name="BeaconsConfirmed">The surveyor states that the measured points are the beacons on the ground.</param>
public sealed record SignSurveyRequest(string SurveyorName, string Licence, bool BeaconsConfirmed, string? Remarks);
public sealed record ReturnSurveyRequest(string Remarks);
