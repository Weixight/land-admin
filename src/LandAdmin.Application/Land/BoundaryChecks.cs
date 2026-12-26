using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Domain.Land;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace LandAdmin.Application.Land;

/// <summary>Compares a boundary with the signed boundaries around it, so the same ground is not given out twice.</summary>
public sealed class BoundaryChecks(IApplicationDbContext db, Boundaries boundaries)
{
    /// <summary>
    /// Neighbours share beacons, and two measurements of one beacon differ by a few centimetres. Only a clash
    /// wider than this counts.
    /// </summary>
    public const double ToleranceMetres = 0.10;

    /// <summary>The same for a boundary read from paper, which is less exact.</summary>
    public const double PlanToleranceMetres = 0.50;

    private const int MostConflicts = 5;

    /// <summary>Whether the corners, in this order, make a boundary that does not cross itself.</summary>
    public static bool IsSimple(IReadOnlyList<GeoPoint> corners) =>
        ToPolygon(new LocalPlane(corners), corners).IsValid;

    /// <inheritdoc cref="IsSimple(IReadOnlyList{GeoPoint})"/>
    public static bool IsSimple(IReadOnlyList<PlanePoint> corners) => Boundaries.ToPolygon(corners).IsValid;

    private static string Called(string? name, string reference) => string.IsNullOrWhiteSpace(name) ? reference : $"{name} ({reference})";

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
            select new { l.Reference, l.Name, Survey = s }).ToListAsync(ct);
        foreach (var n in neighbours)
        {
            var overlap = subject.Intersection(ToPolygon(plane, n.Survey));
            if (IsWide(overlap)) conflicts.Add($"Overlaps {Called(n.Name, n.Reference)} by {overlap.Area:#,0.0} m².");
        }

        if (land.ParentId is { } parentId)
        {
            var parent = await (
                from l in db.LandUnits.AsNoTracking()
                join s in db.BoundarySurveys.AsNoTracking() on l.SignedSurveyId equals s.Id
                where l.Id == parentId
                select new { l.Reference, l.Name, Survey = s }).FirstOrDefaultAsync(ct);
            if (parent is not null)
            {
                var outside = subject.Difference(ToPolygon(plane, parent.Survey));
                if (IsWide(outside)) conflicts.Add($"Goes outside {Called(parent.Name, parent.Reference)} by {outside.Area:#,0.0} m².");
            }
        }
        else
        {
            var allotments = await (
                from l in db.LandUnits.AsNoTracking()
                join s in db.BoundarySurveys.AsNoTracking() on l.SignedSurveyId equals s.Id
                where l.ParentId == land.Id
                orderby l.Reference
                select new { l.Reference, l.Name, Survey = s }).ToListAsync(ct);
            foreach (var a in allotments)
            {
                var outside = ToPolygon(plane, a.Survey).Difference(subject);
                if (IsWide(outside)) conflicts.Add($"Leaves {outside.Area:#,0.0} m² of allotment {Called(a.Name, a.Reference)} outside.");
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
        if (plan.Grid is not { } grid) return [];
        var subject = Boundaries.ToPolygon(plan.Corners.OrderBy(c => c.Sequence).Select(c => c.Position).ToList());
        var conflicts = new List<string>();

        // Two plans' Local grids are unrelated, so only the pieces laid out on this one can be checked.
        if (grid != PlanGrid.Local)
        {
            foreach (var other in await boundaries.OnGridAsync(db.LandUnits.Where(l => l.Id != land.Id && l.ParentId == land.ParentId), grid, false, false, ct))
            {
                var overlap = subject.Intersection(Boundaries.ToPolygon(other.Corners));
                if (IsWide(overlap, PlanToleranceMetres)) conflicts.Add($"Overlaps {Called(other.Land.Name, other.Land.Reference)} by {overlap.Area:#,0.0} m².");
            }
            foreach (var parent in await boundaries.OnGridAsync(db.LandUnits.Where(l => l.Id == land.ParentId), grid, false, false, ct))
            {
                var outside = subject.Difference(Boundaries.ToPolygon(parent.Corners));
                if (IsWide(outside, PlanToleranceMetres)) conflicts.Add($"Goes outside {Called(parent.Land.Name, parent.Land.Reference)} by {outside.Area:#,0.0} m².");
            }
        }
        foreach (var piece in await boundaries.OnGridAsync(db.LandUnits.Where(l => l.ParentId == land.Id), grid, true, false, ct))
        {
            var outside = Boundaries.ToPolygon(piece.Corners).Difference(subject);
            if (IsWide(outside, PlanToleranceMetres)) conflicts.Add($"Leaves {outside.Area:#,0.0} m² of allotment {Called(piece.Land.Name, piece.Land.Reference)} outside.");
        }
        return conflicts.Count <= MostConflicts ? conflicts : [.. conflicts.Take(MostConflicts), $"And {conflicts.Count - MostConflicts:#,0} more like this."];
    }

    /// <summary>Shrinking a strip by half the tolerance on each side makes it vanish if it is narrower than the tolerance.</summary>
    private static bool IsWide(Geometry g, double tolerance = ToleranceMetres) => !g.IsEmpty && !g.Buffer(-tolerance / 2).IsEmpty;

    private static Polygon ToPolygon(LocalPlane plane, BoundarySurvey s) =>
        ToPolygon(plane, s.Points.OrderBy(p => p.Sequence).Select(p => p.Position).ToList());

    private static Polygon ToPolygon(LocalPlane plane, IReadOnlyList<GeoPoint> corners) =>
        Boundaries.ToPolygon(corners.Select(plane.Project).ToList());
}
