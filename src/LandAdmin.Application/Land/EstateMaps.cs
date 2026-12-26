using System.Text.RegularExpressions;
using LandAdmin.Application.Audit;
using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Contracts;
using LandAdmin.Domain.Land;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Land;

/// <summary>Draws an estate, and places new plots and farm parcels on it.</summary>
public sealed partial class EstateMaps(IApplicationDbContext db, LandRegister register, Boundaries boundaries, AuditLog audit)
{
    private const double FeetToMetres = 1 / PlotSize.FeetPerMetre;

    public async Task<Result<EstateMapDto>> GetAsync(Guid landId, CancellationToken ct)
    {
        var land = await db.LandUnits.AsNoTracking().FirstOrDefaultAsync(l => l.Id == landId, ct);
        if (land is null) return LandRegister.NoLand();
        if (land.Kind != LandKind.WholeLand) return Error.Validation("land", "Open the map of the whole land.");
        if (await DrawAsync(land, ct) is not { } drawn)
            return new EstateMapDto(landId, null, [], [], await db.LandUnits.CountAsync(l => l.ParentId == landId, ct));
        return new EstateMapDto(landId, drawn.Grid.ToString(), ToPoints(drawn.Boundary ?? []),
            drawn.Pieces.Select(p => new MapParcelDto(p.Land.Id, LabelOf(p.Land), ToPoints(p.Corners))).ToList(),
            await db.LandUnits.CountAsync(l => l.ParentId == landId, ct) - drawn.Pieces.Count);
    }

    public async Task<Result<DividedLandDto>> PreviewDivideAsync(Guid landId, DivideLandRequest req, CancellationToken ct)
    {
        var land = await db.LandUnits.AsNoTracking().FirstOrDefaultAsync(l => l.Id == landId, ct);
        if (await DivideAsync(land, req, ct) is var divided && divided.Error is { } error) return error;
        var (drawn, rows, _) = divided.Value;
        var plot = req.PlotWidthFeet * req.PlotDepthFeet * LandArea.SquareMetresPerSquareFoot;
        var plots = rows.SelectMany(r => r.Plots.Select((corners, i) => new MapParcelDto(Guid.Empty, $"{r.Block}{i + 1}", ToPoints(corners)))).ToList();
        var used = drawn.Pieces.Sum(p => PlaneFigure.SquareMetres(p.Corners));
        return new DividedLandDto(plots, plot, plot * plots.Count, PlaneFigure.SquareMetres(drawn.Boundary!) - used - plot * plots.Count);
    }

    public async Task<Result<EstateMapDto>> SaveDivideAsync(Guid landId, DivideLandRequest req, CancellationToken ct)
    {
        var land = await db.LandUnits.FirstOrDefaultAsync(l => l.Id == landId, ct);
        if (await DivideAsync(land, req, ct) is var divided && divided.Error is { } error) return error;
        var (drawn, rows, use) = divided.Value;
        if (rows.Count == 0) return Error.Conflict("No plot of this size fits. Try a smaller plot or a narrower road.");

        // The size is copied onto each plot; it need not be one of the estate's own list.
        var size = new PlotSize(null, req.PlotWidthFeet, req.PlotDepthFeet, null);
        var pieces = new List<LandUnit>();
        foreach (var (block, plots) in rows)
            for (var i = 0; i < plots.Count; i++)
            {
                var piece = land!.Allot($"{land.Reference}-{block}-{i + 1:000}", "", 1, AreaUnit.Plot, size, use ?? LandUse.Residential, block);
                piece.Place(drawn.Grid, plots[i]);
                pieces.Add(piece);
            }
        if (await ProblemAsync(land!, pieces, ct) is { } problem) return problem;
        db.LandUnits.AddRange(pieces);
        audit.Record("land.set_out", "Land", land!.Id.ToString(), $"{pieces.Count:#,0} pieces, {pieces[0].Reference} to {pieces[^1].Reference}: {size.Name} each");
        if (await register.SaveAsync(ct) is { } clash) return clash;
        return await GetAsync(landId, ct);
    }

    public async Task<Result<CutPreviewDto>> PreviewCutAsync(Guid landId, CutLandRequest req, CancellationToken ct)
    {
        var land = await db.LandUnits.AsNoTracking().FirstOrDefaultAsync(l => l.Id == landId, ct);
        if (await CutAsync(land, req, ct) is var cut && cut.Error is { } error) return error;
        return new CutPreviewDto(ToPoints(cut.Value.Corners), PlaneFigure.SquareMetres(cut.Value.Corners), cut.Value.Open);
    }

    public async Task<Result<LandDto>> SaveCutAsync(Guid landId, CutLandRequest req, CancellationToken ct)
    {
        var land = await db.LandUnits.FirstOrDefaultAsync(l => l.Id == landId, ct);
        if (await CutAsync(land, req, ct) is var cut && cut.Error is { } error) return error;
        if (await register.PlanPieceAsync(req.Size, null, req.Use, ct) is var planned && planned.Error is { } wrong) return wrong;
        var name = req.Name.Clean() ?? "";
        if (name.Length > 200) return Error.Validation("name", "The name can be up to 200 characters.");

        var reference = req.Reference.Clean();
        if (reference is null)
        {
            var taken = (await db.LandUnits.Where(l => l.ParentId == landId).Select(l => l.Reference).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            reference = Enumerable.Range(1, taken.Count + 1).Select(n => $"{land!.Reference}-F-{n:000}").First(r => !taken.Contains(r));
        }
        if (reference.Length > 60) return Error.Validation("reference", "The reference can be up to 60 characters.");

        var (unit, plot, use) = planned.Value;
        var piece = land!.Allot(reference, name, req.Size.Quantity, unit, plot, use ?? LandUse.Farmland, req.Reference.Clean() is null ? "F" : null);
        piece.Place(cut.Value.Grid, cut.Value.Corners);
        if (await ProblemAsync(land, [piece], ct) is { } problem) return problem;
        db.LandUnits.Add(piece);
        audit.Record("land.allotted", "Land", piece.Id.ToString(), $"{piece.Reference} from {land.Reference}: {req.Size.Quantity:0.####} {unit}");
        if (await register.SaveAsync(ct) is { } clash) return clash;
        return (await register.ToDtosAsync(db.LandUnits.Where(l => l.Id == piece.Id), ct))[0];
    }

    /// <summary>The corners of one land from its best boundary, for finding them on the ground.</summary>
    public async Task<Result<LandCornersDto>> CornersAsync(Guid landId, CancellationToken ct)
    {
        var land = await db.LandUnits.AsNoTracking().FirstOrDefaultAsync(l => l.Id == landId, ct);
        if (land is null) return LandRegister.NoLand();
        var whole = land.ParentId is { } parentId ? await db.LandUnits.AsNoTracking().SingleAsync(l => l.Id == parentId, ct) : land;
        // Its own survey is on GPS positions even when the estate's map isn't.
        var ownGrid = await db.BoundarySurveys.Where(s => s.Id == land.SignedSurveyId).Select(s => (double?)s.WestLongitude).FirstOrDefaultAsync(ct) is { } west
            ? PlanGrids.ForLongitude(west) : null;
        if ((ownGrid ?? await boundaries.GridOfAsync(whole, ct)) is not { } grid
            || (await boundaries.OnGridAsync(db.LandUnits.Where(l => l.Id == landId), grid, true, land.ParentId is null, ct)) is not [var found])
            return new LandCornersDto(landId, land.Reference, null, null, []);
        return new LandCornersDto(landId, land.Reference, found.Source, grid.ToString(), found.Corners.Select((c, i) =>
        {
            GeoPoint? at = grid.Wgs84Zone() is { } zone ? Utm.Unproject(new UtmPoint(zone, true, c.East, c.North)) : null;
            return new PlanPositionDto((i + 1).ToString(), c.East, c.North, at?.Latitude, at?.Longitude);
        }).ToList());
    }

    /// <summary>Every survey and paper plan here, newest first.</summary>
    public async Task<IReadOnlyList<SurveyRecordDto>> RecordsAsync(int? take, CancellationToken ct)
    {
        var limit = Math.Clamp(take ?? Queries.DefaultTake, 1, Queries.MaxTake);
        var surveys = await (from s in db.BoundarySurveys
                             join l in db.LandUnits on s.LandUnitId equals l.Id
                             orderby s.CreatedAt descending
                             select new { s.Id, LandId = l.Id, l.Reference, l.Name, s.Method, s.SquareMetres, s.CreatedAt, s.Status }).Take(limit).ToListAsync(ct);
        var plans = await (from p in db.PaperPlans
                           join l in db.LandUnits on p.LandUnitId equals l.Id
                           orderby p.CreatedAt descending
                           select new { p.Id, LandId = l.Id, l.Reference, l.Name, p.Method, p.SquareMetres, p.CreatedAt, p.AdoptedAt }).Take(limit).ToListAsync(ct);
        return surveys.Select(s => new SurveyRecordDto(s.Id, "Survey", s.LandId, s.Reference, s.Name, s.Method.ToString(), s.SquareMetres, s.CreatedAt, s.Status.ToString()))
            .Concat(plans.Select(p => new SurveyRecordDto(p.Id, "Plan", p.LandId, p.Reference, p.Name, p.Method?.ToString(), p.SquareMetres, p.CreatedAt,
                PaperPlans.StatusOf(p.AdoptedAt is not null, p.Method is not null))))
            .OrderByDescending(r => r.AddedAt).Take(limit).ToList();
    }

    /// <summary>"GF-A-012" in block A becomes A12. Anything else keeps the end of its reference.</summary>
    internal static string LabelOf(LandUnit l) =>
        l.Block is { } block && NumberAtEnd().Match(l.Reference) is { Success: true } m ? $"{block}{int.Parse(m.Value)}"
        : l.Reference.Length <= 12 ? l.Reference : l.Reference[(l.Reference.LastIndexOf('-') + 1)..];

    [GeneratedRegex(@"\d{1,6}$")]
    private static partial Regex NumberAtEnd();

    private static IReadOnlyList<MapPoint> ToPoints(IReadOnlyList<PlanePoint> corners) =>
        corners.Select(c => new MapPoint(Math.Round(c.East, 3), Math.Round(c.North, 3))).ToList();

    private sealed record Drawing(PlanGrid Grid, IReadOnlyList<PlanePoint>? Boundary, IReadOnlyList<(LandUnit Land, IReadOnlyList<PlanePoint> Corners, string Source)> Pieces);

    private async Task<Drawing?> DrawAsync(LandUnit land, CancellationToken ct)
    {
        if (await boundaries.GridOfAsync(land, ct) is not { } grid) return null;
        var whole = await boundaries.OnGridAsync(db.LandUnits.Where(l => l.Id == land.Id), grid, false, true, ct);
        return new Drawing(grid, whole.Count == 0 ? null : whole[0].Corners,
            await boundaries.OnGridAsync(db.LandUnits.Where(l => l.ParentId == land.Id), grid, true, false, ct));
    }

    private async Task<Result<Drawing>> BoundedAsync(LandUnit? land, CancellationToken ct)
    {
        if (land is null) return LandRegister.NoLand();
        if (land.Kind != LandKind.WholeLand) return Error.Validation("land", "Only a whole land can be divided.");
        return await DrawAsync(land, ct) is { Boundary: not null } drawn ? drawn
            : Error.Conflict($"{land.Reference} has no boundary yet. Survey it, or digitise its paper plan and adopt it first.");
    }

    private async Task<Result<(Drawing, IReadOnlyList<(string Block, IReadOnlyList<IReadOnlyList<PlanePoint>> Plots)>, LandUse?)>> DivideAsync(
        LandUnit? land, DivideLandRequest req, CancellationToken ct)
    {
        if (await BoundedAsync(land, ct) is var bounded && bounded.Error is { } error) return error;
        if (req.PlotWidthFeet is not (>= 10 and <= 2000) || req.PlotDepthFeet is not (>= 10 and <= 2000)) return Error.Validation("plot", "A plot's width and depth must be between 10 and 2,000 feet.");
        if (!LandArea.IsValidPlotSize(req.PlotWidthFeet * req.PlotDepthFeet * LandArea.SquareMetresPerSquareFoot)) return Error.Validation("plot", "A plot must be between 50 and 100,000 square metres.");
        if (req.RoadFeet is not (>= 0 and <= 300)) return Error.Validation("road", "The road must be between 0 and 300 feet wide.");
        if (!LandRegister.TryUse(req.Use, out var use)) return LandRegister.UnknownUse();

        var drawn = bounded.Value!;
        var rows = LayoutPlanner.Divide(drawn.Boundary!, drawn.Pieces.Select(p => p.Corners), req.PlotWidthFeet * FeetToMetres, req.PlotDepthFeet * FeetToMetres, req.RoadFeet * FeetToMetres);
        if (rows is null) return Error.Validation("plot", $"That makes more than {LayoutPlanner.MaxPlots:#,0} plots. Use larger plots.");
        var usedBlocks = (await db.LandUnits.Where(l => l.ParentId == land!.Id && l.Block != null).Select(l => l.Block!).Distinct().ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = BlockNames().Where(n => !usedBlocks.Contains(n));
        return (drawn, rows.Zip(names, (plots, block) => (block, plots)).ToList(), use);
    }

    /// <summary>A to Z, then AA, AB and so on.</summary>
    private static IEnumerable<string> BlockNames()
    {
        for (var i = 0; ; i++) yield return i < 26 ? ((char)('A' + i)).ToString() : $"{(char)('A' + i / 26 - 1)}{(char)('A' + i % 26)}";
    }

    private async Task<Result<(PlanGrid Grid, IReadOnlyList<PlanePoint> Corners, double Open)>> CutAsync(LandUnit? land, CutLandRequest req, CancellationToken ct)
    {
        if (await BoundedAsync(land, ct) is var bounded && bounded.Error is { } error) return error;
        if (await register.PlanPieceAsync(req.Size, null, req.Use, ct) is var planned && planned.Error is { } wrong) return wrong;
        var drawn = bounded.Value!;
        var wanted = LandArea.ToSquareMetres(req.Size.Quantity, planned.Value.Unit, planned.Value.Plot.SquareMetres);
        var open = LayoutPlanner.LargestOpen(drawn.Boundary!, drawn.Pieces.Select(p => p.Corners));
        if (open is null || wanted > open.Area * 1.0005)
            return Error.Conflict($"The largest open piece of {land!.Reference} is {(open?.Area ?? 0) / LandArea.SquareMetresPerAcre:#,0.0} acres.");
        return LayoutPlanner.Cut(open, wanted) is { } corners ? (drawn.Grid, corners, open.Area)
            : Error.Conflict("That size can't be cut in one piece here. Try a different size.");
    }

    private async Task<Error?> ProblemAsync(LandUnit land, IReadOnlyList<LandUnit> pieces, CancellationToken ct)
    {
        if (pieces.Any(p => p.Reference.Length > 60)) return Error.Validation("reference", $"{land.Reference} is too long a reference to number its plots.");
        var references = pieces.Select(p => p.Reference).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var taken = (await db.LandUnits.Where(l => l.Reference.StartsWith(land.Reference) || l.ParentId == land.Id).Select(l => l.Reference).ToListAsync(ct)).FirstOrDefault(references.Contains)
            ?? (pieces.Count == 1 ? await db.LandUnits.Where(l => l.Reference == pieces[0].Reference).Select(l => l.Reference).FirstOrDefaultAsync(ct) : null);
        if (taken is not null) return Error.Conflict($"{taken} is already used here.");
        return await register.RoomProblemAsync(land, pieces.Sum(p => p.AllottedSquareMetres!.Value), pieces.Count == 1 ? "This piece needs" : "This layout needs", ct);
    }
}
