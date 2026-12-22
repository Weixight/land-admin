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

    private static readonly GeometryFactory Geometry = new();

    /// <summary>Whether the corners, in this order, make a boundary that does not cross itself.</summary>
    public static bool IsSimple(IReadOnlyList<GeoPoint> corners) =>
        ToPolygon(new LocalPlane(corners), corners).IsValid;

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

    /// <summary>Shrinking a strip by half the tolerance on each side makes it vanish if it is narrower than the tolerance.</summary>
    private static bool IsWide(Geometry g) => !g.IsEmpty && !g.Buffer(-ToleranceMetres / 2).IsEmpty;

    private static Polygon ToPolygon(LocalPlane plane, BoundarySurvey s) =>
        ToPolygon(plane, s.Points.OrderBy(p => p.Sequence).Select(p => p.Position).ToList());

    private static Polygon ToPolygon(LocalPlane plane, IReadOnlyList<GeoPoint> corners)
    {
        var ring = corners.Select(plane.Project).Select(p => new Coordinate(p.East, p.North)).ToList();
        ring.Add(ring[0].Copy());
        return Geometry.CreatePolygon(ring.ToArray());
    }
}
