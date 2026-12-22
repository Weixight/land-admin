import 'dart:async';
import 'dart:convert';
import 'dart:math' as math;
import 'dart:typed_data';

import '../geodesy.dart';
import '../nmea.dart';
import 'receiver_link.dart';

/// A pretend receiver for trying the survey steps with no equipment. It stands on made-up beacons and sends the same
/// NMEA text a real one would. Offered only in development builds, and the server never grades it as title-grade.
class PracticeLink implements ReceiverLink {
  PracticeLink(this.name, this.corners, {this.interval = const Duration(seconds: 1), int? seed}) : _random = math.Random(seed) {
    _out.onListen = () => _timer = Timer.periodic(interval, (_) => _send());
    _out.onCancel = () => _timer?.cancel();
  }

  /// One plot of 60 ft by 120 ft.
  factory PracticeLink.plot() => PracticeLink('Practice: one plot', rectangle(7.4000, 3.9000, 18.288, 36.576));

  /// An irregular parcel of about 37.6 hectares.
  factory PracticeLink.estate() => PracticeLink('Practice: whole estate', const [
        GeoPoint(7.41000000000, 3.91000000000, 235),
        GeoPoint(7.41545419639, 3.91096344836, 235),
        GeoPoint(7.41507570077, 3.91529719330, 235),
        GeoPoint(7.41160282371, 3.91591064897, 235),
        GeoPoint(7.40858643213, 3.91481081930, 235),
      ]);

  static List<GeoPoint> rectangle(double lat, double lon, double width, double depth) {
    const height = 235.0;
    final dLat = depth / 110577, dLon = width / (111320 * math.cos(lat * math.pi / 180));
    return [GeoPoint(lat, lon, height), GeoPoint(lat + dLat, lon, height), GeoPoint(lat + dLat, lon + dLon, height), GeoPoint(lat, lon + dLon, height)];
  }

  final List<GeoPoint> corners;
  final Duration interval;
  final math.Random _random;
  final _out = StreamController<Uint8List>();
  Timer? _timer;
  int _corner = 0;
  var _clock = DateTime.utc(2026);

  /// Walks to the next beacon, and back to the first after the last.
  void walkOn() => _corner = (_corner + 1) % corners.length;

  void _send() {
    _clock = _clock.add(const Duration(seconds: 1));
    final c = corners[_corner];
    double wobble() => (_random.nextDouble() - 0.5) * 0.012 / 111000;
    String two(int v) => v.toString().padLeft(2, '0');
    final time = '${two(_clock.hour)}${two(_clock.minute)}${two(_clock.second)}.00';
    final gga = 'GNGGA,$time,${_angle(c.latitude + wobble(), 2)},N,${_angle(c.longitude + wobble(), 3)},E,4,24,0.6,${(c.height - 23).toStringAsFixed(3)},M,23.000,M,1.0,0001';
    final gst = 'GNGST,$time,0.012,0.009,0.008,20.0,0.008,0.009,0.017';
    _out.add(ascii.encode(NmeaReader.frame(gga) + NmeaReader.frame(gst)));
  }

  static String _angle(double degrees, int width) {
    final whole = degrees.floor();
    return whole.toString().padLeft(width, '0') + ((degrees - whole) * 60).toStringAsFixed(7).padLeft(10, '0');
  }

  @override
  final String name;
  @override
  Stream<Uint8List> get bytes => _out.stream;
  @override
  Future<void> write(Uint8List data) async {}
  @override
  Future<void> close() async {
    _timer?.cancel();
    if (!_out.isClosed) unawaited(_out.close());
  }
}
