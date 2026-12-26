using System.Globalization;
using System.Text.RegularExpressions;

namespace LandAdmin.Domain.Land;

/// <summary>One side of a boundary as a plan states it. The bearing is in degrees clockwise from north.</summary>
public readonly record struct TraverseLeg(double Bearing, double Metres);

/// <summary>Rebuilds a boundary from the bearings and distances written on a plan.</summary>
public sealed class Traverse
{
    private readonly IReadOnlyList<TraverseLeg> _legs;

    /// <param name="legs">Every side in order, including the last one back to the first corner.</param>
    /// <param name="adjust">
    /// Spreads the closing error over the corners in proportion to the distance travelled (the Bowditch rule).
    /// Without it the last side takes the whole error.
    /// </param>
    public Traverse(PlanePoint start, IReadOnlyList<TraverseLeg> legs, bool adjust)
    {
        if (legs.Count < 3) throw new ArgumentException("A boundary needs at least three sides.", nameof(legs));
        _legs = legs;

        var raw = new List<(PlanePoint At, double Travelled)> { (start, 0) };
        foreach (var leg in legs)
        {
            var (sin, cos) = Math.SinCos(double.DegreesToRadians(leg.Bearing));
            var (at, travelled) = raw[^1];
            raw.Add((new PlanePoint(at.East + leg.Metres * sin, at.North + leg.Metres * cos), travelled + leg.Metres));
        }

        var (end, length) = raw[^1];
        Error = new PlanePoint(end.East - start.East, end.North - start.North);
        Misclosure = start.DistanceTo(end);
        Precision = Misclosure < 0.001 ? null : length / Misclosure;
        Corners = raw.Take(legs.Count).Select(r =>
        {
            var share = adjust ? r.Travelled / length : 0;
            return new PlanePoint(r.At.East - Error.East * share, r.At.North - Error.North * share);
        }).ToList();
    }

    public IReadOnlyList<PlanePoint> Corners { get; }

    /// <summary>How far, in metres, the last side ends from the first corner.</summary>
    public double Misclosure { get; }

    /// <summary>The closing error as "one in" this many: 5,000 means 1 m in 5 km. Null when it closes exactly.</summary>
    public double? Precision { get; }
    private PlanePoint Error { get; }

    /// <summary>
    /// The sides whose distance alone could explain the closing error. A misread distance moves the end point along
    /// that side's own bearing, so those are the sides that run the same way as the error.
    /// </summary>
    public IReadOnlyList<int> SuspectDistances()
    {
        var direction = PlaneFigure.Bearing(default, Error);
        return Enumerable.Range(0, _legs.Count).Where(i =>
        {
            var apart = Math.Abs(direction - _legs[i].Bearing) % 180;
            return Math.Min(apart, 180 - apart) < 2;
        }).ToList();
    }
}

/// <summary>Reads bearings the way survey plans write them.</summary>
public static partial class Bearings
{
    /// <summary>
    /// Accepts a whole-circle bearing (45°30'15", 45 30 15, or decimal degrees such as 45.504) or a quadrant one
    /// (N 45°30' E). Returns null when it is not a bearing.
    /// </summary>
    public static double? Parse(string? text)
    {
        var m = Pattern().Match(text?.Trim() ?? "");
        if (!m.Success) return null;
        var degrees = Number(m, "d");
        var (minutes, seconds) = (Number(m, "m"), Number(m, "s"));
        if (minutes >= 60 || seconds >= 60 || (m.Groups["m"].Success && degrees % 1 != 0) || (m.Groups["s"].Success && minutes % 1 != 0)) return null;
        var angle = degrees + minutes / 60 + seconds / 3600;

        var (from, to) = (m.Groups["from"].Value.ToUpperInvariant(), m.Groups["to"].Value.ToUpperInvariant());
        if (from.Length != to.Length) return null;
        if (from.Length == 0) return angle <= 360 ? angle % 360 : null;
        if (angle > 90) return null;
        return (from, to) switch
        {
            ("N", "E") => angle,
            ("S", "E") => 180 - angle,
            ("S", "W") => 180 + angle,
            _ => (360 - angle) % 360,
        };
    }

    private static double Number(Match m, string group) =>
        m.Groups[group].Success ? double.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture) : 0;

    // Degrees, minutes and seconds must be kept apart by a mark or a space: "1230" could mean several things.
    [GeneratedRegex("""^(?<from>[NS])?\s*(?<d>\d{1,3}(\.\d{1,10})?)((\s*[°º˚d:]\s*|\s+)(?<m>\d{1,2}(\.\d{1,8})?)((\s*['’′m:]\s*|\s+)(?<s>\d{1,2}(\.\d{1,6})?))?\s*(''|["”″s'’′m])?)?\s*[°º˚d]?\s*(?<to>[EW])?$""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
