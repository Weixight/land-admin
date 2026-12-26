namespace LandAdmin.Domain.Land;

/// <summary>Lengths and areas of a closed boundary drawn on a flat grid, given by its corners in order.</summary>
public static class PlaneFigure
{
    public static double SquareMetres(IReadOnlyList<PlanePoint> corners)
    {
        // Measured from the first corner, so large grid coordinates don't cost precision.
        double twice = 0;
        var o = corners[0];
        for (var i = 0; i < corners.Count; i++)
        {
            var (p, q) = (corners[i], corners[(i + 1) % corners.Count]);
            twice += (p.East - o.East) * (q.North - o.North) - (q.East - o.East) * (p.North - o.North);
        }
        return Math.Abs(twice) / 2;
    }

    public static double PerimeterMetres(IReadOnlyList<PlanePoint> corners) =>
        corners.Select((p, i) => p.DistanceTo(corners[(i + 1) % corners.Count])).Sum();

    /// <summary>Degrees clockwise from grid north, from 0 up to 360.</summary>
    public static double Bearing(PlanePoint from, PlanePoint to) =>
        (double.RadiansToDegrees(Math.Atan2(to.East - from.East, to.North - from.North)) + 360) % 360;
}
