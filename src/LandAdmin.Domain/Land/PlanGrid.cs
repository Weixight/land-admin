namespace LandAdmin.Domain.Land;

/// <summary>The grid that a paper plan's coordinates are written on.</summary>
public enum PlanGrid
{
    /// <summary>The plan's own grid, or none: the shape and size are known but not the place.</summary>
    Local = 1,

    Wgs84Utm31 = 2,
    Wgs84Utm32 = 3,
    Wgs84Utm33 = 4,

    // Older Nigerian plans. These stay on their own grid: the published conversion to WGS 84 is only good to
    // several metres, so they are never placed on a map or compared with a GPS survey.
    MinnaUtm31 = 5,
    MinnaUtm32 = 6,
    MinnaUtm33 = 7,
    MinnaWestBelt = 8,
    MinnaMidBelt = 9,
    MinnaEastBelt = 10,
}

public static class PlanGrids
{
    /// <summary>The UTM zone when the grid is on WGS 84, the same datum GPS uses. Null for every other grid.</summary>
    public static int? Wgs84Zone(this PlanGrid grid) => grid switch
    {
        PlanGrid.Wgs84Utm31 => 31,
        PlanGrid.Wgs84Utm32 => 32,
        PlanGrid.Wgs84Utm33 => 33,
        _ => null,
    };

    /// <summary>The WGS 84 grid a GPS position belongs to. Null outside Nigeria's three zones.</summary>
    public static PlanGrid? ForLongitude(double longitude) => Utm.ZoneOf(longitude) switch
    {
        31 => PlanGrid.Wgs84Utm31,
        32 => PlanGrid.Wgs84Utm32,
        33 => PlanGrid.Wgs84Utm33,
        _ => null,
    };

    /// <summary>Whether the position could be in Nigeria on this grid. Catches swapped or mistyped coordinates.</summary>
    public static bool IsPlausible(this PlanGrid grid, PlanePoint p) => grid switch
    {
        PlanGrid.Local => Math.Abs(p.East) < 1e8 && Math.Abs(p.North) < 1e8,
        PlanGrid.MinnaWestBelt or PlanGrid.MinnaMidBelt or PlanGrid.MinnaEastBelt => p is { East: > 0 and < 1_600_000, North: > 0 and < 1_200_000 },
        _ => p is { East: > 100_000 and < 900_000, North: > 440_000 and < 1_560_000 },
    };
}
