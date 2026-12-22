import 'dart:math' as math;

/// A WGS 84 position: degrees, and metres above the ellipsoid.
class GeoPoint {
  const GeoPoint(this.latitude, this.longitude, [this.height = 0]);
  final double latitude;
  final double longitude;
  final double height;
}

/// Metres east and north of a local origin, on the ground.
class PlanePoint {
  const PlanePoint(this.east, this.north);
  final double east;
  final double north;

  double distanceTo(PlanePoint o) => math.sqrt(math.pow(east - o.east, 2) + math.pow(north - o.north, 2));
}

const _a = 6378137.0;
const _f = 1 / 298.257223563;
const _e2 = _f * (2 - _f);
double _rad(double degrees) => degrees * math.pi / 180;

/// A flat plane touching the ellipsoid at the land's centre and mean height, so lengths on it are ground
/// lengths. The server uses the same method (LandAdmin.Domain/Land/Geometry.cs) and its figures are the ones kept.
class LocalPlane {
  LocalPlane(List<GeoPoint> points)
      : _lat = _rad(points.fold(0.0, (s, p) => s + p.latitude) / points.length),
        _lon = _rad(points.fold(0.0, (s, p) => s + p.longitude) / points.length),
        _height = points.fold(0.0, (s, p) => s + p.height) / points.length;

  final double _lat, _lon, _height;
  late final _origin = _earthCentred(_lat, _lon);

  PlanePoint project(GeoPoint p) {
    final (x, y, z) = _earthCentred(_rad(p.latitude), _rad(p.longitude));
    final (dx, dy, dz) = (x - _origin.$1, y - _origin.$2, z - _origin.$3);
    final (sLat, cLat, sLon, cLon) = (math.sin(_lat), math.cos(_lat), math.sin(_lon), math.cos(_lon));
    return PlanePoint(-sLon * dx + cLon * dy, -sLat * cLon * dx - sLat * sLon * dy + cLat * dz);
  }

  (double, double, double) _earthCentred(double lat, double lon) {
    final s = math.sin(lat), c = math.cos(lat);
    final n = _a / math.sqrt(1 - _e2 * s * s);
    return ((n + _height) * c * math.cos(lon), (n + _height) * c * math.sin(lon), (n * (1 - _e2) + _height) * s);
  }
}

class BoundarySide {
  const BoundarySide(this.from, this.to, this.metres, this.gridBearing);
  final int from;
  final int to;
  final double metres;

  /// Clockwise from UTM grid north, in degrees.
  final double gridBearing;
}

/// The measurements of a closed boundary given by its corners in order.
class BoundaryFigure {
  BoundaryFigure(this.corners)
      : assert(corners.length >= 3),
        plane = LocalPlane(corners) {
    points = corners.map(plane.project).toList();
    var twice = 0.0, around = 0.0;
    for (var i = 0; i < points.length; i++) {
      final p = points[i], q = points[(i + 1) % points.length];
      twice += p.east * q.north - q.east * p.north;
      around += p.distanceTo(q);
    }
    squareMetres = twice.abs() / 2;
    perimeter = around;
  }

  final List<GeoPoint> corners;
  final LocalPlane plane;
  late final List<PlanePoint> points;
  late final double squareMetres;
  late final double perimeter;

  double distanceFromStart(GeoPoint p) => plane.project(p).distanceTo(points.first);

  List<BoundarySide> sides() {
    final zone = utmZone(corners.first.longitude);
    final grid = [for (final c in corners) toUtm(c, zone: zone)];
    return [
      for (var i = 0; i < points.length; i++)
        () {
          final j = (i + 1) % points.length;
          final bearing = math.atan2(grid[j].easting - grid[i].easting, grid[j].northing - grid[i].northing) * 180 / math.pi;
          return BoundarySide(i, j, points[i].distanceTo(points[j]), (bearing + 360) % 360);
        }(),
    ];
  }

  /// Plus or minus on the area at 95% confidence, from each corner's one-sigma horizontal accuracy.
  double areaUncertainty(List<double> accuracies) {
    var variance = 0.0;
    for (var i = 0; i < points.length; i++) {
      final span = points[(i + 1) % points.length].distanceTo(points[(i + points.length - 1) % points.length]);
      variance += span * span * accuracies[i] * accuracies[i] / 8;
    }
    return 1.96 * math.sqrt(variance);
  }

  /// Whether any two sides cross, which means the beacons were not captured in order.
  bool get crossesItself {
    double turn(PlanePoint a, PlanePoint b, PlanePoint c) =>
        (b.east - a.east) * (c.north - a.north) - (b.north - a.north) * (c.east - a.east);
    final n = points.length;
    for (var i = 0; i < n; i++) {
      for (var j = i + 2; j < n; j++) {
        if (i == 0 && j == n - 1) continue; // These two share the first beacon.
        final a = points[i], b = points[i + 1], c = points[j], d = points[(j + 1) % n];
        if (turn(a, b, c) * turn(a, b, d) < 0 && turn(c, d, a) * turn(c, d, b) < 0) return true;
      }
    }
    return false;
  }
}

class UtmPoint {
  const UtmPoint(this.zone, this.isNorth, this.easting, this.northing);
  final int zone;
  final bool isNorth;
  final double easting;
  final double northing;
}

int utmZone(double longitude) => (((longitude + 180) / 6).floor() + 1).clamp(1, 60);

double _sinh(double x) => (math.exp(x) - math.exp(-x)) / 2;
double _cosh(double x) => (math.exp(x) + math.exp(-x)) / 2;
double _atanh(double x) => 0.5 * math.log((1 + x) / (1 - x));

/// UTM on WGS 84, by the Krüger series.
UtmPoint toUtm(GeoPoint p, {int? zone}) {
  final z = zone ?? utmZone(p.longitude);
  const n = _f / (2 - _f);
  const n2 = n * n, n3 = n2 * n;
  const radius = _a / (1 + n) * (1 + n2 / 4 + n2 * n2 / 64);
  const alpha = [n / 2 - 2 * n2 / 3 + 5 * n3 / 16, 13 * n2 / 48 - 3 * n3 / 5, 61 * n3 / 240];

  final lat = _rad(p.latitude), dLon = _rad(p.longitude - (z * 6 - 183));
  final e = 2 * math.sqrt(n) / (1 + n);
  final t = _sinh(_atanh(math.sin(lat)) - e * _atanh(e * math.sin(lat)));
  final xi = math.atan2(t, math.cos(dLon));
  final eta = _atanh(math.sin(dLon) / math.sqrt(1 + t * t));
  var x = eta, y = xi;
  for (var j = 1; j <= 3; j++) {
    x += alpha[j - 1] * math.cos(2 * j * xi) * _sinh(2 * j * eta);
    y += alpha[j - 1] * math.sin(2 * j * xi) * _cosh(2 * j * eta);
  }
  final north = p.latitude >= 0;
  return UtmPoint(z, north, 500000 + 0.9996 * radius * x, (north ? 0 : 10000000) + 0.9996 * radius * y);
}

/// For example 034° 07′ 30″, the way bearings are written on a survey plan.
String formatBearing(double degrees) {
  var seconds = (degrees * 3600).round() % (360 * 3600);
  final d = seconds ~/ 3600;
  seconds %= 3600;
  String two(int v) => v.toString().padLeft(2, '0');
  return '${d.toString().padLeft(3, '0')}° ${two(seconds ~/ 60)}′ ${two(seconds % 60)}″';
}
