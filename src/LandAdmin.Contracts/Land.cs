namespace LandAdmin.Contracts;

/// <summary>A size of plot this ministry or estate allots. The standard one is what "one plot" means unless another is chosen.</summary>
public sealed record PlotSizeDto(Guid Id, string Name, double? WidthFeet, double? DepthFeet, double SquareMetres, bool IsStandard);

/// <summary>Give both sides in feet, or else the area. Without a name, the size itself is the name.</summary>
public sealed record SavePlotSizeRequest(string? Name, double? WidthFeet, double? DepthFeet, double? SquareMetres);

/// <summary>A size on the basis it was allotted: Plot, Acre, Hectare or SquareMetre.</summary>
public sealed record LandSizeDto(double Quantity, string Unit);

/// <param name="StatedSize">The size on the land's title documents, in acres, hectares or square metres. Used until the land has a boundary.</param>
public sealed record CreateLandRequest(string Reference, string? Name, LandSizeDto? StatedSize = null);

/// <param name="PlotSizeId">Which of the estate's plot sizes to allot. The standard one if left out.</param>
/// <param name="Use">Residential, Commercial, Industrial, Farmland, Mixed, or Reserved for land the estate keeps.</param>
/// <param name="Block">The block of the layout it is in, such as "A".</param>
public sealed record CreateAllotmentRequest(string Reference, string? Name, LandSizeDto Size, Guid? PlotSizeId = null, string? Use = null, string? Block = null);

/// <summary>
/// Sets out many equal pieces at once. They are numbered on from <paramref name="FirstNumber"/>, so block "A" of
/// land "GF" becomes GF-A-001, GF-A-002 and so on.
/// </summary>
public sealed record SetOutLayoutRequest(string Block, int FirstNumber, int Count, LandSizeDto Size, Guid? PlotSizeId = null, string? Use = null);

/// <summary>An entire parcel (Kind WholeLand) or one allotment inside it (Kind Allotment).</summary>
/// <param name="PlanSquareMetres">The size from its adopted paper plan.</param>
/// <param name="Availability">Available, Reserved, Allotted or Kept (by the estate). Empty for a whole land.</param>
/// <param name="SubscriberName">Who the land is reserved for or allotted to.</param>
/// <param name="Standing">Paying, Overdue or Paid. Only filled for people who may see payments.</param>
/// <param name="Label">Its short name on the map, such as A12.</param>
public sealed record LandDto(
    Guid Id, Guid? ParentId, string Kind, string Reference, string Name, string PlotSizeName, double PlotSquareMetres,
    LandSizeDto? AllottedSize, double? AllottedSquareMetres, double? SurveyedSquareMetres, Guid? SignedSurveyId, int AllotmentCount,
    string? Use, string? Block, double? StatedSquareMetres, double? PlanSquareMetres, Guid? AdoptedPlanId,
    string? Availability, Guid? AllocationId, string? SubscriberName, string? Standing, string Label);

/// <summary>A land with its allotments, surveys and paper plans. The totals are for a whole land.</summary>
public sealed record LandDetailDto(
    LandDto Land, IReadOnlyList<LandDto> Allotments, IReadOnlyList<SurveySummaryDto> Surveys,
    double AllottedSquareMetres, double? RemainingSquareMetres, IReadOnlyList<PlanSummaryDto> Plans);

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
