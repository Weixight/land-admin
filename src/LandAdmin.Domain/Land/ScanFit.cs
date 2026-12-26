namespace LandAdmin.Domain.Land;

/// <summary>A place on the scan, in pixels right and down from its top left corner, and where that place is on the grid.</summary>
public readonly record struct ScanControl(double X, double Y, PlanePoint Grid);

/// <summary>
/// Turns places traced on a scan into grid positions: the scale, turn and shift that best fit the control points.
/// It does not stretch or skew, so a photo taken at an angle shows up as a poor fit instead of being hidden.
/// </summary>
public sealed class ScanFit
{
    private readonly double _a, _b;
    private readonly PlanePoint _scanCentre, _gridCentre;

    public ScanFit(IReadOnlyList<ScanControl> controls)
    {
        if (controls.Count < 2) throw new ArgumentException("Give at least two control points.", nameof(controls));
        // The scan's Y runs down and the grid's north runs up.
        var scan = controls.Select(c => new PlanePoint(c.X, -c.Y)).ToList();
        _scanCentre = Centre(scan);
        _gridCentre = Centre(controls.Select(c => c.Grid).ToList());

        double spread = 0, along = 0, across = 0;
        for (var i = 0; i < scan.Count; i++)
        {
            var (x, y) = (scan[i].East - _scanCentre.East, scan[i].North - _scanCentre.North);
            var (e, n) = (controls[i].Grid.East - _gridCentre.East, controls[i].Grid.North - _gridCentre.North);
            spread += x * x + y * y;
            along += x * e + y * n;
            across += x * n - y * e;
        }
        if (spread < 1 || (along == 0 && across == 0)) throw new ArgumentException("The control points must be apart from each other.", nameof(controls));
        (_a, _b) = (along / spread, across / spread);
        ErrorMetres = Math.Sqrt(controls.Average(c => Math.Pow(ToGrid(c.X, c.Y).DistanceTo(c.Grid), 2)));
    }

    public double MetresPerPixel => Math.Sqrt(_a * _a + _b * _b);

    /// <summary>How far the control points miss the fit, on average (RMS). With only two it is always zero.</summary>
    public double ErrorMetres { get; }

    public PlanePoint ToGrid(double x, double y)
    {
        var (dx, dy) = (x - _scanCentre.East, -y - _scanCentre.North);
        return new PlanePoint(_gridCentre.East + _a * dx - _b * dy, _gridCentre.North + _b * dx + _a * dy);
    }

    private static PlanePoint Centre(IReadOnlyList<PlanePoint> p) => new(p.Average(x => x.East), p.Average(x => x.North));
}
