import 'dart:math' as math;

import 'geodesy.dart';
import 'gnss_fix.dart';
import 'survey_draft.dart';
import 'title_grade.dart';

/// Turns a run of steady readings on one beacon into one point.
///
/// With a receiver, a single bad reading starts the run again: a beacon is only accepted on unbroken RTK-fixed
/// readings that agree with each other. With the phone, readings are averaged to smooth out some of the noise.
class PointAverager {
  PointAverager(this.method, {this.antennaHeight});

  static const minRtkTime = Duration(seconds: 4);
  static const maxRtkSpread = 0.05;
  static const phoneReadings = 10;
  static const maxPhoneAccuracy = 15.0;

  final SurveyMethod method;

  /// Metres from the ground to the antenna, taken off the height.
  final double? antennaHeight;

  final _fixes = <GnssFix>[];

  /// What the surveyor should do or wait for, if a reading was refused.
  String? problem;

  bool get isPhone => method == SurveyMethod.phoneGps;
  int get needed => isPhone ? phoneReadings : TitleGrade.minReadings;
  int get count => _fixes.length;
  double get progress => math.min(1, count / needed);

  /// Whether enough good readings are in. A receiver sending ten a second still has to stay put for a few seconds.
  bool get isDone =>
      count >= needed && (isPhone || _fixes.last.receivedAt.difference(_fixes.first.receivedAt) >= minRtkTime);

  void add(GnssFix fix) {
    final bad = _problemWith(fix);
    if (bad != null) {
      problem = bad;
      if (!isPhone) _fixes.clear();
      return;
    }
    if (!isPhone && _fixes.isNotEmpty) {
      final plane = LocalPlane([_fixes.first.position]);
      if (plane.project(fix.position).distanceTo(plane.project(_fixes.first.position)) > maxRtkSpread) {
        problem = 'The pole moved. Hold it steady on the beacon.';
        _fixes.clear();
      }
    }
    if (_fixes.isNotEmpty) problem = null;
    _fixes.add(fix);
  }

  String? _problemWith(GnssFix fix) {
    if (fix.isMocked) return 'A fake-location app is on. Turn it off to survey.';
    if (!isPhone) return TitleGrade.problemWith(fix);
    if (fix.quality == FixQuality.none || fix.horizontalAccuracy == null) return 'Waiting for GPS.';
    if (fix.horizontalAccuracy! > maxPhoneAccuracy) {
      return 'GPS is only good to ${fix.horizontalAccuracy!.round()} m here. Move into the open.';
    }
    return null;
  }

  SurveyPoint toPoint(String label) {
    double mean(double Function(GnssFix) of) => _fixes.fold(0.0, (s, f) => s + of(f)) / count;
    double? worst(double? Function(GnssFix) of) => _fixes.map(of).nonNulls.fold<double?>(null, (m, v) => m == null ? v : math.max(m, v));

    final lat = mean((f) => f.latitude), lon = mean((f) => f.longitude);
    final heights = _fixes.map((f) => f.ellipsoidHeight).nonNulls.toList();
    final height = heights.length == count ? heights.reduce((a, b) => a + b) / count - (antennaHeight ?? 0) : null;

    // Readings a second apart share the same errors, so averaging doesn't earn a better figure than the device
    // gave. If they scatter more than it claimed, the scatter is the honest figure.
    final plane = LocalPlane([GeoPoint(lat, lon)]);
    final centre = plane.project(GeoPoint(lat, lon));
    final scatter = math.sqrt(mean((f) => math.pow(plane.project(GeoPoint(f.latitude, f.longitude)).distanceTo(centre), 2).toDouble()));

    return SurveyPoint(
      label: label,
      latitude: lat,
      longitude: lon,
      ellipsoidHeight: height,
      horizontalAccuracy: math.max(math.max(mean((f) => f.horizontalAccuracy!), scatter), 0.001),
      fix: _fixes.last.quality,
      satellites: _fixes.map((f) => f.satellites).reduce(math.min),
      hdop: worst((f) => f.hdop),
      correctionAge: worst((f) => f.correctionAge),
      readings: count,
      observedAt: _fixes.last.receivedAt,
    );
  }
}
