using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Domain.Land;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace LandAdmin.Application.Land;

/// <summary>Finds the best boundary known for each land, drawn on one grid.</summary>
public sealed class Boundaries(IApplicationDbContext db)
{
    private static readonly GeometryFactory Geometry = new();

    internal static Polygon ToPolygon(IReadOnlyList<PlanePoint> corners)
    {
        var ring = corners.Select(p => new Coordinate(p.East, p.North)).ToList();
        ring.Add(ring[0].Copy());
        return Geometry.CreatePolygon(ring.ToArray());
    }

    /// <summary>
    /// The grid to draw a whole land on. Pieces already placed decide it, so that a later survey on another grid
    /// doesn't make them vanish from the map.
    /// </summary>
    internal async Task<PlanGrid?> GridOfAsync(LandUnit land, CancellationToken ct)
    {
        if (await db.LandUnits.Where(l => l.ParentId == land.Id && l.OutlineGrid != null).GroupBy(l => l.OutlineGrid)
                .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefaultAsync(ct) is { } placed) return placed;
        if (await db.BoundarySurveys.Where(s => s.Id == land.SignedSurveyId).Select(s => (double?)s.WestLongitude).FirstOrDefaultAsync(ct) is { } west
            && PlanGrids.ForLongitude(west) is { } surveyed) return surveyed;
        return await db.PaperPlans.Where(p => p.Id == land.AdoptedPlanId).Select(p => p.Grid).FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// The boundaries of these lands that can be drawn on the grid: the signed survey, else the paper plan, else where
    /// the layout put it.
    /// </summary>
    /// <param name="sharesLocal">Set when the lands' own plans use the very same Local grid. Two plans' Local grids are otherwise unrelated.</param>
    internal async Task<IReadOnlyList<(LandUnit Land, IReadOnlyList<PlanePoint> Corners, string Source)>> OnGridAsync(
        IQueryable<LandUnit> lands, PlanGrid grid, bool includeLayout, bool sharesLocal, CancellationToken ct)
    {
        var rows = await lands.AsNoTracking().OrderBy(l => l.Reference).ToListAsync(ct);
        var surveys = new Dictionary<Guid, BoundarySurvey>();
        if (grid.Wgs84Zone() is not null)
            surveys = await (from l in lands join s in db.BoundarySurveys on l.SignedSurveyId equals s.Id select s).AsNoTracking().ToDictionaryAsync(s => s.Id, ct);
        var plans = new Dictionary<Guid, PaperPlan>();
        if (grid != PlanGrid.Local || sharesLocal)
            plans = await (from l in lands join p in db.PaperPlans on l.AdoptedPlanId equals p.Id where p.Grid == grid select p).AsNoTracking().ToDictionaryAsync(p => p.Id, ct);

        var found = new List<(LandUnit, IReadOnlyList<PlanePoint>, string)>();
        foreach (var land in rows)
        {
            if (land.SignedSurveyId is { } surveyId && surveys.TryGetValue(surveyId, out var survey))
                found.Add((land, survey.Points.OrderBy(p => p.Sequence).Select(p => Utm.Project(p.Position, grid.Wgs84Zone())).Select(u => new PlanePoint(u.Easting, u.Northing)).ToList(), "Survey"));
            else if (land.AdoptedPlanId is { } planId && plans.TryGetValue(planId, out var plan))
                found.Add((land, plan.Corners.OrderBy(c => c.Sequence).Select(c => c.Position).ToList(), "PaperPlan"));
            else if (includeLayout && land.OutlineGrid == grid && land.Outline is { } outline)
                found.Add((land, outline, "Layout"));
        }
        return found;
    }
}
