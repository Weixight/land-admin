import 'package:flutter_test/flutter_test.dart';
import 'package:land_admin/survey/area_units.dart';
import 'package:land_admin/survey/geodesy.dart';

/// The same reference figures as tests/LandAdmin.Api.Tests/GeometryTests.cs, worked out with PROJ.
void main() {
  const plot = [
    GeoPoint(7.40000000000, 3.90000000000),
    GeoPoint(7.40023868169, 3.90013804548),
    GeoPoint(7.40016978020, 3.90025759635),
    GeoPoint(7.39993109847, 3.90011955097),
  ];
  const estate = [
    GeoPoint(7.41000000000, 3.91000000000),
    GeoPoint(7.41545419639, 3.91096344836),
    GeoPoint(7.41507570077, 3.91529719330),
    GeoPoint(7.41160282371, 3.91591064897),
    GeoPoint(7.40858643213, 3.91481081930),
  ];

  test('a plot and a whole estate measure the same as the reference', () {
    final small = BoundaryFigure(plot);
    expect(small.squareMetres, closeTo(464.5155, 0.005));
    expect(small.perimeter, closeTo(91.44, 0.001));
    expect(small.sides().map((s) => s.metres.toStringAsFixed(2)), ['30.48', '15.24', '30.48', '15.24']);

    final large = BoundaryFigure(estate);
    expect(large.squareMetres, closeTo(375900.762, 0.05));
    expect(large.perimeter, closeTo(2391.3763, 0.001));
  });

  test('UTM matches the reference in zones 31 and 32', () {
    final p = toUtm(plot[1]);
    expect(p.zone, 31);
    expect(p.easting, closeTo(599338.0275, 0.001));
    expect(p.northing, closeTo(818094.7577, 0.001));
    final abuja = toUtm(const GeoPoint(9.0765, 7.3986));
    expect(abuja.zone, 32);
    expect(abuja.easting, closeTo(323998.9537, 0.001));
    expect(abuja.northing, closeTo(1003697.9049, 0.001));
  });

  test('beacons captured out of order are noticed', () {
    expect(BoundaryFigure(plot).crossesItself, isFalse);
    expect(BoundaryFigure(estate).crossesItself, isFalse);
    expect(BoundaryFigure([plot[0], plot[2], plot[1], plot[3]]).crossesItself, isTrue);
  });

  test('bearings are written in degrees, minutes and seconds', () {
    expect(formatBearing(34.125), '034° 07′ 30″');
    expect(formatBearing(359.99999), '000° 00′ 00″');
  });

  test('areas show in plots, acres and hectares', () {
    expect(AreaUnit.plot.format(AreaUnit.defaultPlot, AreaUnit.defaultPlot), '1 plot');
    expect(AreaUnit.plot.format(1672.25, AreaUnit.defaultPlot), '2.5 plots');
    expect(AreaUnit.acre.format(40468.564224, 1), '10 acres');
    expect(AreaUnit.hectare.format(375900, 1), '37.59 hectares');
    expect(AreaUnit.squareMetre.format(1234567.89, 1), '1,234,567.9 m²');
  });
}
