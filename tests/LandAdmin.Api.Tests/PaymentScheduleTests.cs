using LandAdmin.Application.Land;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;

namespace LandAdmin.Api.Tests;

public sealed class PaymentScheduleTests
{
    private static readonly DateOnly Agreed = new(2026, 1, 31);

    [Fact]
    public void Monthly_payments_fall_due_and_become_overdue_the_day_after()
    {
        var plan = new PaymentSchedule(1_000_000, 100_000, 7, Agreed);
        Assert.Equal(1_000_000, plan.Steps().Last().Total); // the odd kobo is in the last one
        Assert.Equal((Agreed, 100_000m), plan.Next(0));
        Assert.Equal(0, plan.Overdue(0, Agreed));
        Assert.Equal(100_000, plan.Overdue(0, Agreed.AddDays(1)));

        var february = new DateOnly(2026, 2, 28);
        Assert.Equal((february, 128_571.43m), plan.Next(100_000));
        Assert.Equal(PaymentStanding.Paying, plan.Standing(100_000, february));
        Assert.Equal(PaymentStanding.Overdue, plan.Standing(100_000, february.AddDays(1)));
        Assert.Equal((february, 28_571.43m), plan.Next(200_000));
        Assert.Equal(900_000, plan.Overdue(100_000, new DateOnly(2030, 1, 1)));
        Assert.Equal(PaymentStanding.Paid, plan.Standing(1_000_000, new DateOnly(2030, 1, 1)));
        Assert.Null(plan.Next(1_000_000));
    }

    [Fact]
    public void Without_months_everything_is_due_at_once()
    {
        var plan = new PaymentSchedule(500, 500, 0, Agreed);
        Assert.Equal((Agreed, 300m), plan.Next(200));
        Assert.Equal(300, plan.Overdue(200, Agreed.AddDays(1)));
    }
}

public sealed class LayoutPlannerTests
{
    private static List<PlanePoint> Ring(params (double E, double N)[] corners) => corners.Select(c => new PlanePoint(600_000 + c.E, 800_000 + c.N)).ToList();
    private static double Area(IReadOnlyList<PlanePoint> p) => PlaneFigure.SquareMetres(p);

    [Theory]
    [InlineData(0)]
    [InlineData(17)]
    [InlineData(45)]
    [InlineData(-80)]
    public void Plots_fill_the_land_without_touching_each_other_or_its_edge(double degrees)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        var land = Ring(new (double E, double N)[] { (0, 0), (0, 200), (300, 260), (420, 0) }.Select(p => (p.E * cos - p.N * sin, p.E * sin + p.N * cos)).ToArray());
        var plots = LayoutPlanner.Divide(land, [], 18.288, 36.576, 12.192)!.SelectMany(r => r).ToList();
        Assert.InRange(plots.Sum(Area) / Area(land), 0.45, 0.85);
        Assert.All(plots, p => Assert.Equal(18.288 * 36.576, Area(p), 1e-3));

        var whole = Shape(land).Buffer(0.02);
        var shapes = plots.Select(Shape).ToList();
        Assert.All(shapes, s => Assert.True(whole.Covers(s)));
        for (var i = 0; i < shapes.Count; i++)
            for (var j = i + 1; j < shapes.Count; j++)
                Assert.True(shapes[i].Intersection(shapes[j]).Area < 0.01);

        // What is already placed is left alone.
        var again = LayoutPlanner.Divide(land, plots.Take(10), 18.288, 36.576, 12.192)!.SelectMany(r => r).Select(Shape).ToList();
        Assert.All(again, s => Assert.All(shapes.Take(10), t => Assert.True(s.Intersection(t).Area < 4)));
    }

    [Fact]
    public void Too_many_plots_are_refused() =>
        Assert.Null(LayoutPlanner.Divide(Ring((0, 0), (0, 5000), (5000, 5000), (5000, 0)), [], 10, 10, 0));

    [Fact]
    public void Farms_are_cut_to_an_exact_size_one_beside_the_other()
    {
        var land = Ring((0, 0), (-150, 1500), (900, 1900), (2100, 1300), (1900, 100));
        var taken = new List<IReadOnlyList<PlanePoint>>();
        foreach (var acres in new[] { 300, 120.5, 40 })
        {
            var piece = LayoutPlanner.Cut(LayoutPlanner.LargestOpen(land, taken)!, acres * LandArea.SquareMetresPerAcre)!;
            Assert.Equal(acres * LandArea.SquareMetresPerAcre, Area(piece), 0.5);
            Assert.All(taken, t => Assert.True(Shape(t).Intersection(Shape(piece)).Area < 0.5));
            taken.Add(piece.Select(p => new PlanePoint(Math.Round(p.East, 4), Math.Round(p.North, 4))).ToList()); // as it is stored
        }
        // Each starts where the last one ends, with no sliver reaching back over it.
        Assert.All(taken.Zip(taken.Skip(1)), t => Assert.Equal(t.First.Max(p => p.East), t.Second.Min(p => p.East), 0.01));
        var rest = LayoutPlanner.LargestOpen(land, taken)!;
        Assert.Equal(Area(land) - taken.Sum(Area), rest.Area, 5.0); // a millimetre along kilometres of edge
        Assert.Equal(rest.Area, Area(LayoutPlanner.Cut(rest, rest.Area)!), 0.5);
        Assert.Null(LayoutPlanner.Cut(rest, rest.Area * 1.01));
    }

    private static NetTopologySuite.Geometries.Polygon Shape(IReadOnlyList<PlanePoint> p) =>
        new(new NetTopologySuite.Geometries.LinearRing(p.Append(p[0]).Select(c => new NetTopologySuite.Geometries.Coordinate(c.East, c.North)).ToArray()));
}
