using LandAdmin.Domain.Land;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;
using NetTopologySuite.Index.Strtree;
using NetTopologySuite.Operation.OverlayNG;

namespace LandAdmin.Application.Land;

/// <summary>Draws plots and farm parcels inside a boundary.</summary>
public static class LayoutPlanner
{
    public const int MaxPlots = 3000;

    // Overlays are worked out to the millimetre. Finer than that, a neighbour's rounded corners leave hair-thin spikes.
    private static readonly PrecisionModel Millimetre = new(1000);

    // A side road after about this much frontage, so that no row runs on without a turning.
    private const double MetresBetweenSideRoads = 110;

    /// <summary>Rows of plots, back to back in pairs, with a road in front of each pair. Each list is one row.</summary>
    /// <returns>Null when the plots are so small that there would be too many.</returns>
    public static IReadOnlyList<IReadOnlyList<IReadOnlyList<PlanePoint>>>? Divide(
        IReadOnlyList<PlanePoint> boundary, IEnumerable<IReadOnlyList<PlanePoint>> taken, double width, double depth, double road)
    {
        var inside = PreparedGeometryFactory.Prepare(Boundaries.ToPolygon(boundary).Buffer(0.01));
        if (inside.Geometry.Area / (width * depth) > MaxPlots * 2) return null;
        var occupied = new STRtree<Geometry>();
        foreach (var t in taken)
        {
            // A shared edge is not an overlap.
            var shape = Boundaries.ToPolygon(t).Buffer(-0.05);
            if (!shape.IsEmpty) occupied.Insert(shape.EnvelopeInternal, shape);
        }

        // Rows follow the longest side, or run across it when that fits more plots in.
        var (a, b) = boundary.Select((p, i) => (p, boundary[(i + 1) % boundary.Count])).MaxBy(s => s.p.DistanceTo(s.Item2));
        var angle = Math.Atan2(b.North - a.North, b.East - a.East);
        // Letters run west to east, or numbers do, whichever way round the boundary was entered.
        static double Turned(double t) => Math.Cos(t) >= Math.Sin(t) ? t : t + Math.PI;
        var best = new[] { angle, angle + Math.PI / 2 }.Select(t => Rows(boundary, inside, occupied, Turned(t), width, depth, road)).MaxBy(rows => rows.Sum(r => r.Count))!;
        return best.Sum(r => r.Count) > MaxPlots ? null : best;
    }

    private static List<IReadOnlyList<IReadOnlyList<PlanePoint>>> Rows(
        IReadOnlyList<PlanePoint> boundary, IPreparedGeometry inside, STRtree<Geometry> occupied, double angle, double width, double depth, double road)
    {
        var (sin, cos) = Math.SinCos(angle);
        var o = boundary[0];
        var turned = boundary.Select(p => (X: (p.East - o.East) * cos + (p.North - o.North) * sin, Y: (p.North - o.North) * cos - (p.East - o.East) * sin)).ToList();
        PlanePoint At(double x, double y) => new(o.East + x * cos - y * sin, o.North + x * sin + y * cos);
        var (left, right, bottom, top) = (turned.Min(p => p.X), turned.Max(p => p.X), turned.Min(p => p.Y), turned.Max(p => p.Y));
        var beforeSideRoad = Math.Max(1, (int)(MetresBetweenSideRoads / width));

        var rows = new List<IReadOnlyList<IReadOnlyList<PlanePoint>>>();
        var second = false;
        for (var y = bottom + road / 2; y + depth <= top + 0.01; y += depth + (second ? road : 0), second = !second)
        {
            var row = new List<IReadOnlyList<PlanePoint>>();
            var x = left + road / 2;
            for (var k = 1; x + width <= right + 0.01; k++)
            {
                PlanePoint[] plot = [At(x, y), At(x, y + depth), At(x + width, y + depth), At(x + width, y)];
                var shape = Boundaries.ToPolygon(plot);
                if (inside.Covers(shape) && !occupied.Query(shape.EnvelopeInternal).Any(shape.Intersects)) row.Add(plot);
                x += width + (k % beforeSideRoad == 0 ? road : 0);
            }
            if (row.Count > 0) rows.Add(row);
        }
        return rows;
    }

    /// <summary>The largest piece of the land that nothing has been placed on.</summary>
    public static Polygon? LargestOpen(IReadOnlyList<PlanePoint> boundary, IEnumerable<IReadOnlyList<PlanePoint>> taken)
    {
        Geometry open = Boundaries.ToPolygon(boundary);
        var used = taken.Select(t => (Geometry)Boundaries.ToPolygon(t)).ToList();
        if (used.Count > 0) open = OverlayNG.Overlay(open, UnaryUnionNG.Union(used, Millimetre), OverlayNG.DIFFERENCE, Millimetre);
        return Enumerable.Range(0, open.NumGeometries).Select(open.GetGeometryN).OfType<Polygon>().MaxBy(p => p.Area);
    }

    /// <summary>
    /// Cuts an exact area off one side of the open land with a straight line, trying the west side first. Null when no
    /// side gives it in one piece.
    /// </summary>
    public static IReadOnlyList<PlanePoint>? Cut(Polygon open, double squareMetres)
    {
        if (squareMetres > open.Area * 0.9995) return squareMetres <= open.Area * 1.0005 ? Corners(open) : null;
        var box = open.EnvelopeInternal;
        foreach (var side in new Func<double, Envelope>[]
        {
            t => new(box.MinX, box.MinX + t * box.Width, box.MinY, box.MaxY),
            t => new(box.MaxX - t * box.Width, box.MaxX, box.MinY, box.MaxY),
            t => new(box.MinX, box.MaxX, box.MinY, box.MinY + t * box.Height),
            t => new(box.MinX, box.MaxX, box.MaxY - t * box.Height, box.MaxY),
        })
        {
            Geometry Part(double t) => open.Intersection(open.Factory.ToGeometry(side(t)));
            double low = 0, high = 1;
            for (var i = 0; i < 45; i++)
            {
                var middle = (low + high) / 2;
                if (Part(middle).Area < squareMetres) low = middle;
                else high = middle;
            }
            if (Part(high) is Polygon piece && Corners(piece) is { } corners) return corners;
        }
        return null;
    }

    private static IReadOnlyList<PlanePoint>? Corners(Polygon p) =>
        p.NumInteriorRings > 0 ? null : p.ExteriorRing.Coordinates.Take(p.ExteriorRing.NumPoints - 1).Select(c => new PlanePoint(c.X, c.Y)).ToList();
}
