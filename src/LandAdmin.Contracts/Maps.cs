namespace LandAdmin.Contracts;

/// <summary>A position on the estate map's grid, in metres.</summary>
public sealed record MapPoint(double East, double North);

/// <summary>One piece of land drawn on the estate map.</summary>
/// <param name="Label">Short enough to write on the plot, such as A12.</param>
public sealed record MapParcelDto(Guid LandId, string Label, IReadOnlyList<MapPoint> Corners);

/// <summary>The shapes to draw. Who holds each piece and how it is paid for come from the land itself.</summary>
/// <param name="Grid">The grid the positions are on. Empty when nothing has a position yet.</param>
/// <param name="Boundary">The whole land. Empty until it has a survey or an adopted paper plan.</param>
/// <param name="Unplaced">How many pieces have no position, so they are not drawn.</param>
public sealed record EstateMapDto(Guid LandId, string? Grid, IReadOnlyList<MapPoint> Boundary, IReadOnlyList<MapParcelDto> Parcels, int Unplaced);

/// <summary>Divides the free part of a land into rows of plots with roads between them.</summary>
public sealed record DivideLandRequest(double PlotWidthFeet, double PlotDepthFeet, double RoadFeet, string? Use = null);

/// <param name="RestSquareMetres">Roads and open space.</param>
public sealed record DividedLandDto(IReadOnlyList<MapParcelDto> Plots, double PlotSquareMetres, double PlotsSquareMetres, double RestSquareMetres);

/// <summary>Cuts one piece of an exact size from the open part of a land, such as 40 acres of a farm estate.</summary>
/// <param name="Name">What it is for, such as "Oil palm".</param>
public sealed record CutLandRequest(LandSizeDto Size, string? Use = null, string? Name = null, string? Reference = null);

/// <param name="OpenSquareMetres">The largest open piece, which is the most that can be cut.</param>
public sealed record CutPreviewDto(IReadOnlyList<MapPoint> Corners, double SquareMetres, double OpenSquareMetres);

/// <param name="Source">Survey, PaperPlan or Layout.</param>
public sealed record LandCornersDto(Guid LandId, string Reference, string? Source, string? Grid, IReadOnlyList<PlanPositionDto> Corners);

/// <summary>One survey or paper plan, for the list of all of them.</summary>
/// <param name="Kind">Survey or Plan.</param>
public sealed record SurveyRecordDto(
    Guid Id, string Kind, Guid LandId, string LandReference, string LandName, string? Method, double? SquareMetres, DateTimeOffset AddedAt, string Status);
