namespace LandAdmin.Domain.Land;

/// <summary>A WGS 84 position: degrees, and metres above the ellipsoid.</summary>
public readonly record struct GeoPoint(double Latitude, double Longitude, double Height = 0);

/// <summary>Metres east and north of a local origin, on the ground.</summary>
public readonly record struct PlanePoint(double East, double North)
{
    public double DistanceTo(PlanePoint o) => Math.Sqrt((East - o.East) * (East - o.East) + (North - o.North) * (North - o.North));
}

/// <summary>A UTM grid position on WGS 84.</summary>
public readonly record struct UtmPoint(int Zone, bool IsNorth, double Easting, double Northing);

/// <summary>
/// A flat plane touching the ellipsoid at the land's centre and mean height. Lengths on it are ground lengths,
/// which is what a tape would read. Across 10 km the flatness error in area is about one part in a million.
/// </summary>
public sealed class LocalPlane
{
    internal const double A = 6378137.0;
    internal const double F = 1 / 298.257223563;
    private const double E2 = F * (2 - F);

    private readonly double _sinLat, _cosLat, _sinLon, _cosLon, _height;
    private readonly (double X, double Y, double Z) _origin;

    public LocalPlane(IReadOnlyCollection<GeoPoint> points)
    {
        var lat = double.DegreesToRadians(points.Average(p => p.Latitude));
        var lon = double.DegreesToRadians(points.Average(p => p.Longitude));
        _height = points.Average(p => p.Height);
        (_sinLat, _cosLat) = Math.SinCos(lat);
        (_sinLon, _cosLon) = Math.SinCos(lon);
        _origin = ToEarthCentred(lat, lon);
    }

    public PlanePoint Project(GeoPoint p)
    {
        var (x, y, z) = ToEarthCentred(double.DegreesToRadians(p.Latitude), double.DegreesToRadians(p.Longitude));
        var (dx, dy, dz) = (x - _origin.X, y - _origin.Y, z - _origin.Z);
        return new PlanePoint(
            -_sinLon * dx + _cosLon * dy,
            -_sinLat * _cosLon * dx - _sinLat * _sinLon * dy + _cosLat * dz);
    }

    private (double, double, double) ToEarthCentred(double lat, double lon)
    {
        // Every point is taken at the mean height, so a slope does not shift points sideways.
        var (s, c) = Math.SinCos(lat);
        var n = A / Math.Sqrt(1 - E2 * s * s);
        return ((n + _height) * c * Math.Cos(lon), (n + _height) * c * Math.Sin(lon), (n * (1 - E2) + _height) * s);
    }
}

/// <summary>One side of a boundary. The bearing is from UTM grid north, clockwise, in degrees.</summary>
public readonly record struct BoundarySide(int From, int To, double Metres, double GridBearing);

/// <summary>The measurements of a closed boundary given by its corners in order.</summary>
public sealed class BoundaryFigure
{
    private readonly IReadOnlyList<GeoPoint> _corners;
    private readonly PlanePoint[] _plane;

    public BoundaryFigure(IReadOnlyList<GeoPoint> corners)
    {
        if (corners.Count < 3) throw new ArgumentException("A boundary needs at least three corners.", nameof(corners));
        _corners = corners;
        Plane = new LocalPlane(corners);
        _plane = corners.Select(Plane.Project).ToArray();

        SquareMetres = PlaneFigure.SquareMetres(_plane);
        PerimeterMetres = PlaneFigure.PerimeterMetres(_plane);
    }

    public LocalPlane Plane { get; }
    public double SquareMetres { get; }
    public double PerimeterMetres { get; }

    public double DistanceFromStart(GeoPoint p) => Plane.Project(p).DistanceTo(_plane[0]);

    public IReadOnlyList<BoundarySide> Sides()
    {
        var zone = Utm.ZoneOf(_corners[0].Longitude);
        var grid = _corners.Select(c => Utm.Project(c, zone)).ToArray();
        return Enumerable.Range(0, _plane.Length).Select(i =>
        {
            var j = (i + 1) % _plane.Length;
            var bearing = double.RadiansToDegrees(Math.Atan2(grid[j].Easting - grid[i].Easting, grid[j].Northing - grid[i].Northing));
            return new BoundarySide(i, j, _plane[i].DistanceTo(_plane[j]), (bearing + 360) % 360);
        }).ToList();
    }

    /// <summary>
    /// Plus or minus on the area at 95% confidence, from each corner's own one-sigma horizontal accuracy:
    /// moving a corner changes the area by half the distance between its two neighbours.
    /// </summary>
    public double AreaUncertainty(IReadOnlyList<double> accuracies)
    {
        double variance = 0;
        for (var i = 0; i < _plane.Length; i++)
        {
            var span = _plane[(i + 1) % _plane.Length].DistanceTo(_plane[(i + _plane.Length - 1) % _plane.Length]);
            variance += span * span * accuracies[i] * accuracies[i] / 8;
        }
        return 1.96 * Math.Sqrt(variance);
    }
}

/// <summary>UTM on WGS 84, by the Krüger series (accurate to well under a millimetre inside a zone).</summary>
public static class Utm
{
    public static int ZoneOf(double longitude) => Math.Clamp((int)Math.Floor((longitude + 180) / 6) + 1, 1, 60);

    public static UtmPoint Project(GeoPoint p, int? zone = null)
    {
        var z = zone ?? ZoneOf(p.Longitude);
        const double n = LocalPlane.F / (2 - LocalPlane.F);
        const double n2 = n * n, n3 = n2 * n;
        const double a = LocalPlane.A / (1 + n) * (1 + n2 / 4 + n2 * n2 / 64);
        double[] alpha = [n / 2 - 2 * n2 / 3 + 5 * n3 / 16, 13 * n2 / 48 - 3 * n3 / 5, 61 * n3 / 240];

        var lat = double.DegreesToRadians(p.Latitude);
        var dLon = double.DegreesToRadians(p.Longitude - (z * 6 - 183));
        var e = 2 * Math.Sqrt(n) / (1 + n);
        var t = Math.Sinh(Math.Atanh(Math.Sin(lat)) - e * Math.Atanh(e * Math.Sin(lat)));
        var xi = Math.Atan2(t, Math.Cos(dLon));
        var eta = Math.Atanh(Math.Sin(dLon) / Math.Sqrt(1 + t * t));
        var (x, y) = (eta, xi);
        for (var j = 1; j <= 3; j++)
        {
            x += alpha[j - 1] * Math.Cos(2 * j * xi) * Math.Sinh(2 * j * eta);
            y += alpha[j - 1] * Math.Sin(2 * j * xi) * Math.Cosh(2 * j * eta);
        }
        var north = p.Latitude >= 0;
        return new UtmPoint(z, north, 500_000 + 0.9996 * a * x, (north ? 0 : 10_000_000) + 0.9996 * a * y);
    }

    /// <summary>The WGS 84 position of a UTM grid position: the reverse of <see cref="Project"/>.</summary>
    public static GeoPoint Unproject(UtmPoint p)
    {
        const double n = LocalPlane.F / (2 - LocalPlane.F);
        const double n2 = n * n, n3 = n2 * n;
        const double a = LocalPlane.A / (1 + n) * (1 + n2 / 4 + n2 * n2 / 64);
        double[] beta = [n / 2 - 2 * n2 / 3 + 37 * n3 / 96, n2 / 48 + n3 / 15, 17 * n3 / 480];
        double[] delta = [2 * n - 2 * n2 / 3 - 2 * n3, 7 * n2 / 3 - 8 * n3 / 5, 56 * n3 / 15];

        var xi = (p.Northing - (p.IsNorth ? 0 : 10_000_000)) / (0.9996 * a);
        var eta = (p.Easting - 500_000) / (0.9996 * a);
        var (x, y) = (eta, xi);
        for (var j = 1; j <= 3; j++)
        {
            x -= beta[j - 1] * Math.Cos(2 * j * xi) * Math.Sinh(2 * j * eta);
            y -= beta[j - 1] * Math.Sin(2 * j * xi) * Math.Cosh(2 * j * eta);
        }
        var chi = Math.Asin(Math.Sin(y) / Math.Cosh(x));
        var lat = chi;
        for (var j = 1; j <= 3; j++) lat += delta[j - 1] * Math.Sin(2 * j * chi);
        var lon = p.Zone * 6 - 183 + double.RadiansToDegrees(Math.Atan2(Math.Sinh(x), Math.Cos(y)));
        return new GeoPoint(double.RadiansToDegrees(lat), lon);
    }
}
