using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Domain.Land;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace LandAdmin.Application.Land;

/// <summary>Compares a boundary with the signed boundaries around it, so the same ground is not given out twice.</summary>
public sealed class BoundaryChecks(IApplicationDbContext db)
{
    /// <summary>
    /// Neighbours share beacons, and two measurements of one beacon differ by a few centimetres. Only a clash
    /// wider than this counts.
    /// </summary>
    public const double ToleranceMetres = 0.10;

    /// <summary>The same for a boundary read from paper, which is less exact.</summary>
    public const double PlanToleranceMetres = 0.50;

    private static readonly GeometryFactory Geometry = new();

    /// <summary>Whether the corners, in this order, make a boundary that does not cross itself.</summary>
    public static bool IsSimple(IReadOnlyList<GeoPoint> corners) =>
        ToPolygon(new LocalPlane(corners), corners).IsValid;

    /// <inheritdoc cref="IsSimple(IReadOnlyList{GeoPoint})"/>
    public static bool IsSimple(IReadOnlyList<PlanePoint> corners) => ToPolygon(corners).IsValid;

    public async Task<IReadOnlyList<string>> ConflictsAsync(BoundarySurvey survey, LandUnit land, CancellationToken ct)
    {
        var plane = new LocalPlane(survey.Points.Select(p => p.Position).ToList());
        var subject = ToPolygon(plane, survey);
        var conflicts = new List<string>();

        // Lands beside this one: other whole lands, or other allotments in the same whole land.
        var neighbours = await (
            from l in db.LandUnits.AsNoTracking()
            join s in db.BoundarySurveys.AsNoTracking() on l.SignedSurveyId equals s.Id
            where l.Id != land.Id && l.ParentId == land.ParentId
                && s.SouthLatitude <= survey.NorthLatitude && s.NorthLatitude >= survey.SouthLatitude
                && s.WestLongitude <= survey.EastLongitude && s.EastLongitude >= survey.WestLongitude
            orderby l.Reference
            select new { l.Reference, Survey = s }).ToListAsync(ct);
        foreach (var n in neighbours)
        {
            var overlap = subject.Intersection(ToPolygon(plane, n.Survey));
            if (IsWide(overlap)) conflicts.Add($"Overlaps {n.Reference} by {overlap.Area:#,0.0} m².");
        }

        if (land.ParentId is { } parentId)
        {
            var parent = await (
                from l in db.LandUnits.AsNoTracking()
                join s in db.BoundarySurveys.AsNoTracking() on l.SignedSurveyId equals s.Id
                where l.Id == parentId
                select new { l.Reference, Survey = s }).FirstOrDefaultAsync(ct);
            if (parent is not null)
            {
                var outside = subject.Difference(ToPolygon(plane, parent.Survey));
                if (IsWide(outside)) conflicts.Add($"Goes outside {parent.Reference} by {outside.Area:#,0.0} m².");
            }
        }
        else
        {
            var allotments = await (
                from l in db.LandUnits.AsNoTracking()
                join s in db.BoundarySurveys.AsNoTracking() on l.SignedSurveyId equals s.Id
                where l.ParentId == land.Id
                orderby l.Reference
                select new { l.Reference, Survey = s }).ToListAsync(ct);
            foreach (var a in allotments)
            {
                var outside = ToPolygon(plane, a.Survey).Difference(subject);
                if (IsWide(outside)) conflicts.Add($"Leaves {outside.Area:#,0.0} m² of allotment {a.Reference} outside.");
            }
        }
        return conflicts;
    }

    /// <summary>
    /// Compares a digitized paper plan with the land around it. Only boundaries on the same grid can be compared: other
    /// plans written on it and, when it is a WGS 84 grid, signed surveys.
    /// </summary>
    public async Task<IReadOnlyList<string>> ConflictsAsync(PaperPlan plan, LandUnit land, CancellationToken ct)
    {
        if (plan.Grid is not { } grid || grid == PlanGrid.Local) return [];
        var subject = ToPolygon(plan.Corners.OrderBy(c => c.Sequence).Select(c => c.Position).ToList());
        var conflicts = new List<string>();

        foreach (var (reference, other) in await OnGridAsync(db.LandUnits.Where(l => l.Id != land.Id && l.ParentId == land.ParentId), grid, ct))
        {
            var overlap = subject.Intersection(other);
            if (IsWide(overlap, PlanToleranceMetres)) conflicts.Add($"Overlaps {reference} by {overlap.Area:#,0.0} m².");
        }
        foreach (var (reference, parent) in await OnGridAsync(db.LandUnits.Where(l => l.Id == land.ParentId), grid, ct))
        {
            var outside = subject.Difference(parent);
            if (IsWide(outside, PlanToleranceMetres)) conflicts.Add($"Goes outside {reference} by {outside.Area:#,0.0} m².");
        }
        foreach (var (reference, allotment) in await OnGridAsync(db.LandUnits.Where(l => l.ParentId == land.Id), grid, ct))
        {
            var outside = allotment.Difference(subject);
            if (IsWide(outside, PlanToleranceMetres)) conflicts.Add($"Leaves {outside.Area:#,0.0} m² of allotment {reference} outside.");
        }
        return conflicts;
    }

    /// <summary>The boundaries of these lands that can be drawn on the grid. A signed survey counts before a paper plan.</summary>
    private async Task<List<(string Reference, Polygon Boundary)>> OnGridAsync(IQueryable<LandUnit> lands, PlanGrid grid, CancellationToken ct)
    {
        var found = new List<(string, Polygon)>();
        var plans = await (
            from l in lands.AsNoTracking()
            join p in db.PaperPlans.AsNoTracking() on l.AdoptedPlanId equals p.Id
            where p.Grid == grid && l.SignedSurveyId == null
            orderby l.Reference
            select new { l.Reference, Plan = p }).ToListAsync(ct);
        found.AddRange(plans.Select(x => (x.Reference, ToPolygon(x.Plan.Corners.OrderBy(c => c.Sequence).Select(c => c.Position).ToList()))));

        if (grid.Wgs84Zone() is { } zone)
        {
            var surveys = await (
                from l in lands.AsNoTracking()
                join s in db.BoundarySurveys.AsNoTracking() on l.SignedSurveyId equals s.Id
                orderby l.Reference
                select new { l.Reference, Survey = s }).ToListAsync(ct);
            found.AddRange(surveys.Select(x => (x.Reference, ToPolygon(x.Survey.Points.OrderBy(p => p.Sequence)
                .Select(p => Utm.Project(p.Position, zone)).Select(u => new PlanePoint(u.Easting, u.Northing)).ToList()))));
        }
        return found;
    }

    /// <summary>Shrinking a strip by half the tolerance on each side makes it vanish if it is narrower than the tolerance.</summary>
    private static bool IsWide(Geometry g, double tolerance = ToleranceMetres) => !g.IsEmpty && !g.Buffer(-tolerance / 2).IsEmpty;

    private static Polygon ToPolygon(LocalPlane plane, BoundarySurvey s) =>
        ToPolygon(plane, s.Points.OrderBy(p => p.Sequence).Select(p => p.Position).ToList());

    private static Polygon ToPolygon(LocalPlane plane, IReadOnlyList<GeoPoint> corners) =>
        ToPolygon(corners.Select(plane.Project).ToList());

    private static Polygon ToPolygon(IReadOnlyList<PlanePoint> corners)
    {
        var ring = corners.Select(p => new Coordinate(p.East, p.North)).ToList();
        ring.Add(ring[0].Copy());
        return Geometry.CreatePolygon(ring.ToArray());
    }
}
