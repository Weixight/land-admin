import 'dart:math' as math;

import 'geodesy.dart';
import 'gnss_fix.dart';

/// How to get from here to a corner.
class WayTo {
  WayTo(GeoPoint from, GeoPoint to) {
    // One height for both, so that a slope or a missing height doesn't add to the distance.
    final plane = LocalPlane([GeoPoint(from.latitude, from.longitude)]);
    final p = plane.project(GeoPoint(to.latitude, to.longitude)), o = plane.project(GeoPoint(from.latitude, from.longitude));
    metres = o.distanceTo(p);
    bearing = (math.atan2(p.east - o.east, p.north - o.north) * 180 / math.pi + 360) % 360;
  }

  late final double metres;

  /// Degrees clockwise from true north.
  late final double bearing;

  static const _winds = ['north', 'north-east', 'east', 'south-east', 'south', 'south-west', 'west', 'north-west'];
  String get compass => _winds[(bearing / 45).round() % 8];

  /// The turn from the way someone is walking, in words.
  static String turn(double degrees) {
    final d = (degrees + 540) % 360 - 180;
    return switch (d.abs()) {
      < 20 => 'Walk straight ahead',
      > 150 => 'Turn round',
      < 70 => 'Walk ahead and to the ${d > 0 ? 'right' : 'left'}',
      _ => 'Turn ${d > 0 ? 'right' : 'left'}',
    };
  }
}

/// Works out which way someone is walking from their last positions. The phone's compass isn't used, because a steel
/// pole or a car nearby turns it.
class Walking {
  GnssFix? _from;

  /// Degrees clockwise from north, or null while standing still.
  double? course;

  void add(GnssFix fix) {
    final from = _from;
    if (from == null) {
      _from = fix;
      return;
    }
    final way = WayTo(from.position, fix.position);
    // Further than the positions could wander while standing still.
    final step = math.max(1.0, 1.5 * (fix.horizontalAccuracy ?? 5));
    if (way.metres >= step) {
      course = way.bearing;
      _from = fix;
    } else if (fix.receivedAt.difference(from.receivedAt) > const Duration(seconds: 12)) {
      course = null;
      _from = fix;
    }
  }
}
