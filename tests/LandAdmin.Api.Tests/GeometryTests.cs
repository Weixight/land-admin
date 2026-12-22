using LandAdmin.Domain.Land;

namespace LandAdmin.Api.Tests;

/// <summary>
/// Checks the survey maths against PROJ (pyproj 3, geodesic area and EPSG:32631/32632). The mobile app is
/// checked against the same figures in mobile/test/survey/geodesy_test.dart.
/// </summary>
public sealed class GeometryTests
{
    // 100 ft by 50 ft, turned 30 degrees.
    internal static readonly GeoPoint[] Plot =
    [
        new(7.40000000000, 3.90000000000), new(7.40023868169, 3.90013804548),
        new(7.40016978020, 3.90025759635), new(7.39993109847, 3.90011955097),
    ];

    private static readonly GeoPoint[] Estate =
    [
        new(7.41000000000, 3.91000000000), new(7.41545419639, 3.91096344836), new(7.41507570077, 3.91529719330),
        new(7.41160282371, 3.91591064897), new(7.40858643213, 3.91481081930),
    ];

    [Fact]
    public void A_plot_measures_the_same_as_the_reference()
    {
        var f = new BoundaryFigure(Plot);
        Assert.Equal(464.5155, f.SquareMetres, 0.005);
        Assert.Equal(91.4400, f.PerimeterMetres, 0.001);
        Assert.Equal([30.48, 15.24, 30.48, 15.24], f.Sides().Select(s => Math.Round(s.Metres, 2)));
    }

    [Fact]
    public void A_whole_estate_measures_the_same_as_the_reference()
    {
        var f = new BoundaryFigure(Estate);
        Assert.Equal(375900.762, f.SquareMetres, 0.05);
        Assert.Equal(2391.3763, f.PerimeterMetres, 0.001);
    }

    [Fact]
    public void Direction_of_walking_does_not_change_the_area() =>
        Assert.Equal(new BoundaryFigure(Estate).SquareMetres, new BoundaryFigure(Estate.Reverse().ToArray()).SquareMetres, 1e-6);

    [Fact]
    public void Height_above_the_ellipsoid_makes_ground_lengths_longer()
    {
        var high = new BoundaryFigure(Estate.Select(p => p with { Height = 1200 }).ToArray());
        Assert.Equal(2391.3763 * (1 + 1200 / 6_357_000.0), high.PerimeterMetres, 0.01);
    }

    [Fact]
    public void Utm_matches_the_reference()
    {
        var p = Utm.Project(Plot[1]);
        Assert.Equal((31, true), (p.Zone, p.IsNorth));
        Assert.Equal(599338.0275, p.Easting, 0.001);
        Assert.Equal(818094.7577, p.Northing, 0.001);

        var abuja = Utm.Project(new GeoPoint(9.0765, 7.3986));
        Assert.Equal(32, abuja.Zone);
        Assert.Equal(323998.9537, abuja.Easting, 0.001);
        Assert.Equal(1003697.9049, abuja.Northing, 0.001);
    }

    [Fact]
    public void Area_uncertainty_shows_why_phone_gps_cannot_measure_a_plot()
    {
        var f = new BoundaryFigure(Plot);
        Assert.InRange(f.AreaUncertainty([4, 4, 4, 4]), 150, 220);
        Assert.InRange(f.AreaUncertainty([0.015, 0.015, 0.015, 0.015]), 0.4, 1.0);
    }

    [Fact]
    public void Plots_acres_and_hectares_convert_exactly()
    {
        Assert.Equal(668.901888, PlotSize.Standard().SquareMetres, 1e-9);
        Assert.Equal(8093.7128448, LandArea.ToSquareMetres(2, AreaUnit.Acre, 1), 1e-9);
        Assert.Equal(15000, LandArea.ToSquareMetres(1.5, AreaUnit.Hectare, 1), 1e-9);
        Assert.Equal(1200, LandArea.ToSquareMetres(2, AreaUnit.Plot, 600), 1e-9);
    }
}
