namespace LandAdmin.Contracts;

/// <summary>A file that was uploaded, to be attached to a paper plan or a payment by its id.</summary>
public sealed record StoredFileDto(Guid Id, string Name, string ContentType, int Length);

/// <summary>What is printed in a paper plan's title block. Everything is optional, because old plans are often hard to read.</summary>
/// <param name="StatedArea">The area printed on the plan, in acres, hectares or square metres. The app compares it with the one it works out.</param>
public sealed record PlanTitleDto(string? PlanNumber, string? SurveyorName, DateOnly? SurveyedOn, LandSizeDto? StatedArea);

/// <param name="FileId">The scan or photo, uploaded first.</param>
public sealed record ImportPlanRequest(Guid FileId, PlanTitleDto? Title);

/// <summary>A corner on the plan's own grid.</summary>
public sealed record PlanCornerDto(string? Label, double Easting, double Northing);

/// <summary>One side as written on the plan.</summary>
/// <param name="From">The beacon at the start of the side.</param>
/// <param name="Bearing">45°30'15", 45 30 15, 45.504 or N 45°30' E.</param>
public sealed record PlanLegDto(string? From, string Bearing, double Distance);

/// <param name="StartEasting">The first corner's position. Leave both out when the plan gives none and use the Local grid.</param>
/// <param name="Legs">Every side in order, including the last one back to the first corner.</param>
/// <param name="Adjust">Spread the closing error over all the corners (Bowditch) instead of leaving it in the last side.</param>
public sealed record PlanTraverseDto(double? StartEasting, double? StartNorthing, IReadOnlyList<PlanLegDto> Legs, bool Adjust = true);

/// <summary>A place on the scan, in pixels right and down from its top left corner.</summary>
public sealed record ScanPointDto(string? Label, double X, double Y);
public sealed record ScanControlDto(double X, double Y, double Easting, double Northing);

/// <summary>A side whose length is written on the plan, to set the scale of a tracing when no coordinates can be read.</summary>
/// <param name="Bearing">Turns the tracing to north. Without it, the top of the scan is taken as north.</param>
public sealed record ScanKnownSideDto(double FromX, double FromY, double ToX, double ToY, double Distance, string? Bearing);

/// <summary>Give either two or more control points, or one known side.</summary>
/// <param name="Page">The page of a PDF that was traced.</param>
public sealed record PlanTraceDto(IReadOnlyList<ScanPointDto> Corners, IReadOnlyList<ScanControlDto>? Controls, ScanKnownSideDto? KnownSide, int Page = 1);

/// <summary>Turns a paper plan into a boundary. Sending it again replaces the last one.</summary>
/// <param name="Method">Coordinates, BearingsAndDistances or Traced. Fill in the one part that matches.</param>
/// <param name="Grid">Local, Wgs84Utm31 to 33, MinnaUtm31 to 33, or MinnaWestBelt, MinnaMidBelt or MinnaEastBelt.</param>
/// <param name="LengthUnit">Metre (the default) or Foot, for distances. Coordinates are always in metres, except on the Local grid.</param>
public sealed record DigitizePlanRequest(
    string Method, string Grid, string? LengthUnit = null, IReadOnlyList<PlanCornerDto>? Corners = null, PlanTraverseDto? Traverse = null, PlanTraceDto? Trace = null);

public sealed record PlanSummaryDto(Guid Id, string? PlanNumber, string? SurveyorName, DateOnly? SurveyedOn, string Status, double? SquareMetres, DateTimeOffset ImportedAt);

/// <summary>A corner in metres. Latitude and longitude are only given for a plan on a WGS 84 grid.</summary>
public sealed record PlanPositionDto(string Label, double Easting, double Northing, double? Latitude, double? Longitude);
public sealed record PlanSideDto(string From, string To, double Metres, double Bearing);

/// <param name="Status">Imported (only the scan), Digitized, or Adopted as the land's boundary.</param>
/// <param name="Entry">What was typed or traced, to open and correct again.</param>
/// <param name="Precision">The closing error as one in this many. Empty when it closes exactly or has no bearings.</param>
/// <param name="Blocker">Why it can't be adopted yet.</param>
/// <param name="Warnings">Things to check against the paper. These don't stop it being adopted.</param>
/// <param name="Conflicts">Clashes with land around it. These do.</param>
public sealed record PlanDto(
    Guid Id, Guid LandId, string LandReference, string Status, StoredFileDto File, string? PlanNumber, string? SurveyorName, DateOnly? SurveyedOn,
    double? StatedSquareMetres, DigitizePlanRequest? Entry, double? SquareMetres, double? PerimeterMetres, double? Misclosure, double? Precision, double? FitError,
    IReadOnlyList<PlanPositionDto> Corners, IReadOnlyList<PlanSideDto> Sides, string? Blocker, IReadOnlyList<string> Warnings, IReadOnlyList<string> Conflicts,
    DateTimeOffset ImportedAt, string? ImportedByName, DateTimeOffset? AdoptedAt, string? AdoptedByName);
