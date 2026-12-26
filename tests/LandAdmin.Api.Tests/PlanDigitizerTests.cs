using LandAdmin.Application.Land;
using LandAdmin.Contracts;
using LandAdmin.Domain.Land;

namespace LandAdmin.Api.Tests;

public sealed class PlanDigitizerTests
{
    [Theory]
    [InlineData("45°30'15\"", 45.504166667)]
    [InlineData("45 30 15", 45.504166667)]
    [InlineData("045° 30′", 45.5)]
    [InlineData("45.5", 45.5)]
    [InlineData("45:30", 45.5)]
    [InlineData("360", 0)]
    [InlineData("N 45°30' E", 45.5)]
    [InlineData("s45 30e", 134.5)]
    [InlineData("S 45°30'00'' W", 225.5)]
    [InlineData("N45W", 315)]
    public void Reads_bearings_as_plans_write_them(string text, double degrees) => Assert.Equal(degrees, Bearings.Parse(text)!.Value, 1e-6);

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("north")]
    [InlineData("361")]
    [InlineData("45 60")]
    [InlineData("45.5 30")]
    [InlineData("1230")]
    [InlineData("N 95 E")]
    [InlineData("N 45")]
    public void Refuses_what_is_not_a_bearing(string? text) => Assert.Null(Bearings.Parse(text));

    [Fact]
    public void Utm_goes_there_and_back()
    {
        foreach (var (lat, lon) in new[] { (7.3775, 3.9470), (4.3, 5.99), (13.8, 13.2), (9.05, 7.49) })
        {
            var back = Utm.Unproject(Utm.Project(new GeoPoint(lat, lon)));
            Assert.Equal(lat, back.Latitude, 1e-9);
            Assert.Equal(lon, back.Longitude, 1e-9);
        }
    }

    private static DigitizePlanRequest Sides(bool adjust, params (string Bearing, double Distance)[] legs) =>
        new("BearingsAndDistances", "Local", Traverse: new PlanTraverseDto(null, null, legs.Select((l, i) => new PlanLegDto($"PB{i + 1}", l.Bearing, l.Distance)).ToList(), adjust));

    private static PlanFigure Read(DigitizePlanRequest req)
    {
        var result = PlanDigitizer.Read(req);
        Assert.True(result.Succeeded, result.Error?.Detail);
        return result.Value!;
    }

    private static double Area(PlanFigure f) => PlaneFigure.SquareMetres(f.Corners.Select(c => c.Position).ToList());

    [Fact]
    public void Bearings_and_distances_that_close_give_the_shape()
    {
        var f = Read(Sides(true, ("30°", 40), ("120°", 25), ("210°", 40), ("300°", 25)));
        Assert.Equal(1000, Area(f), 1e-6);
        Assert.Null(f.Precision);
        Assert.Empty(f.Notes);
        Assert.Equal(["PB1", "PB2", "PB3", "PB4"], f.Corners.Select(c => c.Label));

        // The same plan with its sides in feet.
        Assert.Equal(1000 * 0.3048 * 0.3048, Area(Read(Sides(true, ("30°", 40), ("120°", 25), ("210°", 40), ("300°", 25)) with { LengthUnit = "Foot" })), 1e-6);
    }

    [Fact]
    public void A_small_closing_error_is_spread_by_distance()
    {
        // Ends 0.10 m too far north after 130.1 m.
        (string, double)[] legs = [("0", 40.1), ("90", 25), ("180", 40), ("270", 25)];
        var f = Read(Sides(true, legs));
        Assert.Equal(0.1, f.Misclosure!.Value, 1e-9);
        Assert.Equal(1301, f.Precision!.Value, 0.01);
        Assert.Equal(40.1 - 0.1 * 40.1 / 130.1, f.Corners[1].Northing, 1e-9);
        Assert.Equal(40.1 - 0.1 * 65.1 / 130.1, f.Corners[2].Northing, 1e-9);
        Assert.Equal(0.1 - 0.1 * 105.1 / 130.1, f.Corners[3].Northing, 1e-9);
        Assert.Equal(0.1, Read(Sides(false, legs)).Corners[3].Northing, 1e-9);
    }

    [Fact]
    public void A_misread_distance_is_pointed_out()
    {
        // The second side is 52.4 m, but was read as 62.4 m.
        var start = new PlanePoint(0, 0);
        PlanePoint[] p = [start, new(10, 60), new(61, 72), new(70, -5)];
        var legs = p.Select((a, i) => (Bearing: PlaneFigure.Bearing(a, p[(i + 1) % 4]), Distance: a.DistanceTo(p[(i + 1) % 4]))).ToArray();
        legs[1].Distance += 10;
        var note = Assert.Single(Read(Sides(true, legs.Select(l => (l.Bearing.ToString("0.0000000", System.Globalization.CultureInfo.InvariantCulture), l.Distance)).ToArray())).Notes);
        Assert.Contains("Check PB2 to PB3: it may be out by about 10.0 m", note);
    }

    [Fact]
    public void A_tracing_is_scaled_turned_and_checked_by_its_control_points()
    {
        // The scan is turned: its right is grid south and its bottom is grid west. One pixel is 0.1 m.
        static ScanControlDto At(double x, double y) => new(x, y, 600_000 - y * 0.1, 800_000 - x * 0.1);
        ScanPointDto[] corners = [new("A", 100, 100), new("B", 400, 100), new("C", 400, 300), new("D", 100, 300)];
        var trace = new PlanTraceDto(corners, [At(0, 0), At(1000, 0), At(1000, 800)], null);
        var f = Read(new DigitizePlanRequest("Traced", "MinnaUtm31", Trace: trace));
        Assert.Equal(30 * 20, Area(f), 1e-6);
        Assert.Equal((599_990, 799_990), (Math.Round(f.Corners[0].Easting, 6), Math.Round(f.Corners[0].Northing, 6)));
        Assert.Equal(0, f.FitError!.Value, 1e-6);

        var wrong = trace with { Controls = [At(0, 0), At(1000, 0) with { Easting = 600_020 }, At(1000, 800)] };
        Assert.True(Read(new DigitizePlanRequest("Traced", "MinnaUtm31", Trace: wrong)).FitError > 5);
        Assert.False(PlanDigitizer.Read(new DigitizePlanRequest("Traced", "MinnaUtm31", Trace: trace with { Controls = [At(5, 5), At(5, 5)] })).Succeeded);
    }

    [Fact]
    public void A_tracing_can_be_scaled_from_one_known_side()
    {
        ScanPointDto[] corners = [new(null, 0, 200), new(null, 0, 0), new(null, 100, 0), new(null, 100, 200)];
        var f = Read(new DigitizePlanRequest("Traced", "Local", Trace: new PlanTraceDto(corners, null, new ScanKnownSideDto(0, 200, 0, 0, 40, "90°"))));
        Assert.Equal(800, Area(f), 1e-6);
        Assert.Equal(90, PlaneFigure.Bearing(f.Corners[0].Position, f.Corners[1].Position), 1e-6);
        Assert.False(PlanDigitizer.Read(new DigitizePlanRequest("Traced", "MinnaUtm31", Trace: new PlanTraceDto(corners, null, new ScanKnownSideDto(0, 200, 0, 0, 40, null)))).Succeeded);
    }

    [Fact]
    public void Bad_entries_are_refused_with_a_reason()
    {
        static string Refused(DigitizePlanRequest r) => PlanDigitizer.Read(r).Error!.Detail;
        PlanCornerDto[] square = [new("A", 600_000, 800_000), new("B", 600_000, 800_050), new("C", 600_050, 800_050), new("D", 600_050, 800_000)];
        DigitizePlanRequest Coords(params PlanCornerDto[] c) => new("Coordinates", "Wgs84Utm31", Corners: c);

        Assert.Equal(4, Read(Coords([.. square, square[0]])).Corners.Count); // the first corner listed again
        Assert.Contains("crosses itself", Refused(Coords(square[0], square[2], square[1], square[3])));
        Assert.Contains("outside Nigeria", Refused(Coords([.. square.Select(c => c with { Northing = 20 })])));
        Assert.Contains("3 to", Refused(Coords(square[0], square[1])));
        Assert.Contains("Side 2", Refused(Sides(true, ("0", 10), ("4530", 10), ("180", 10))));
        Assert.Contains("distance", Refused(Sides(true, ("0", 10), ("90", double.NaN), ("180", 10))));
        Assert.Contains("first corner's coordinates", Refused(Sides(true, ("0", 10), ("90", 10), ("225", 14)) with { Grid = "MinnaUtm31" }));
        Assert.Contains("Choose", Refused(new DigitizePlanRequest("Guess", "Local")));
    }
}
