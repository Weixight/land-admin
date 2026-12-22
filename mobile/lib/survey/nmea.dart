import 'dart:math' as math;

import 'package:clock/clock.dart';

import 'gnss_fix.dart';

/// Reads the NMEA 0183 text that survey receivers of every make can send.
///
/// Position, fix quality and satellites come from GGA; accuracy comes from GST. The two are matched by their
/// time. Bytes can arrive split anywhere, and other data in between (such as raw observations) is skipped.
class NmeaReader {
  static const _maxLine = 200;

  final _line = StringBuffer();
  bool _inSentence = false;

  _Gga? _waiting;
  (String time, double accuracy)? _gst;

  /// The last good GGA sentence, which correction services ask for to find the nearest base station.
  String? lastGga;

  /// Feeds in bytes and returns the fixes they completed.
  List<GnssFix> add(List<int> bytes) {
    final fixes = <GnssFix>[];
    for (final b in bytes) {
      if (b == 0x24) {
        _line.clear();
        _inSentence = true;
      }
      if (!_inSentence) continue;
      if (b == 0x0D || b == 0x0A) {
        _inSentence = false;
        _sentence(_line.toString(), fixes);
        _line.clear();
      } else if (b < 0x20 || b > 0x7E || _line.length >= _maxLine) {
        _inSentence = false;
        _line.clear();
      } else {
        _line.writeCharCode(b);
      }
    }
    return fixes;
  }

  void _sentence(String s, List<GnssFix> out) {
    final star = s.lastIndexOf('*');
    if (star < 7 || star + 3 != s.length) return;
    final body = s.substring(1, star);
    if (int.tryParse(s.substring(star + 1), radix: 16) != checksum(body)) return;
    final f = body.split(',');
    if (f[0].length != 5) return;

    switch (f[0].substring(2)) {
      case 'GGA' when f.length >= 15:
        // The receiver sent no GST for the reading before this one.
        if (_waiting case final w?) out.add(w.toFix(null));
        _waiting = null;
        final gga = _Gga.parse(f);
        if (gga == null) return;
        if (gga.quality != FixQuality.none) lastGga = s;
        if (_gst case (final time, final accuracy) when time == gga.time) {
          out.add(gga.toFix(accuracy));
        } else {
          _waiting = gga;
        }
      case 'GST' when f.length >= 9:
        final lat = double.tryParse(f[6]), lon = double.tryParse(f[7]);
        if (lat == null || lon == null) return;
        final accuracy = math.sqrt(lat * lat + lon * lon);
        _gst = (f[1], accuracy);
        if (_waiting case final w? when w.time == f[1]) {
          out.add(w.toFix(accuracy));
          _waiting = null;
        }
    }
  }

  static int checksum(String body) => body.codeUnits.fold(0, (x, c) => x ^ c);

  /// Wraps a sentence body with its $, checksum and line end.
  static String frame(String body) => '\$$body*${checksum(body).toRadixString(16).toUpperCase().padLeft(2, '0')}\r\n';
}

class _Gga {
  _Gga(this.time, this.latitude, this.longitude, this.quality, this.satellites, this.hdop, this.height, this.age, this.isCoarse);

  final String time;
  final double latitude, longitude;
  final FixQuality quality;
  final int satellites;
  final double? hdop, height, age;
  final bool isCoarse;

  /// Null for a sentence with no usable position in it.
  static _Gga? parse(List<String> f) {
    final quality = FixQuality.fromGga(int.tryParse(f[6]) ?? 0);
    if (quality == FixQuality.none) return _Gga(f[1], 0, 0, quality, int.tryParse(f[7]) ?? 0, null, null, null, false);
    final lat = _angle(f[2], f[3], 'N', 'S'), lon = _angle(f[4], f[5], 'E', 'W');
    if (lat == null || lon == null || lat.abs() > 90 || lon.abs() > 180) return null;
    final altitude = double.tryParse(f[9]), separation = double.tryParse(f[11]);
    return _Gga(f[1], lat, lon, quality, int.tryParse(f[7]) ?? 0, double.tryParse(f[8]),
        altitude == null ? null : altitude + (separation ?? 0), double.tryParse(f[13]),
        // Six decimals of a minute is 2 mm; five is 2 cm.
        math.min(_decimals(f[2]), _decimals(f[4])) < 6);
  }

  /// ddmm.mmmm or dddmm.mmmm to degrees.
  static double? _angle(String value, String side, String positive, String negative) {
    final dot = value.contains('.') ? value.indexOf('.') : value.length;
    if (dot < 3 || (side != positive && side != negative)) return null;
    final degrees = int.tryParse(value.substring(0, dot - 2)), minutes = double.tryParse(value.substring(dot - 2));
    if (degrees == null || minutes == null) return null;
    return (degrees + minutes / 60) * (side == negative ? -1 : 1);
  }

  static int _decimals(String v) => v.contains('.') ? v.length - v.indexOf('.') - 1 : 0;

  GnssFix toFix(double? accuracy) => GnssFix(
        latitude: latitude,
        longitude: longitude,
        ellipsoidHeight: height,
        quality: quality,
        horizontalAccuracy: accuracy,
        satellites: satellites,
        hdop: hdop,
        correctionAge: age,
        isCoarse: isCoarse,
        receivedAt: clock.now().toUtc(),
      );
}
