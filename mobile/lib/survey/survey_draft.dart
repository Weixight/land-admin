import 'geodesy.dart';
import 'gnss_fix.dart';

/// How a boundary was measured. Names match the API.
enum SurveyMethod {
  phoneGps('PhoneGps', 'Phone GPS'),
  rtkReceiver('RtkReceiver', 'RTK receiver'),
  practice('Practice', 'Practice receiver');

  const SurveyMethod(this.apiName, this.label);
  final String apiName;
  final String label;

  static SurveyMethod parse(String name) => values.firstWhere((m) => m.apiName == name);
}

/// One measured corner beacon: the mean of several readings.
class SurveyPoint {
  const SurveyPoint({
    required this.label,
    required this.latitude,
    required this.longitude,
    required this.ellipsoidHeight,
    required this.horizontalAccuracy,
    required this.fix,
    required this.satellites,
    required this.hdop,
    required this.correctionAge,
    required this.readings,
    required this.observedAt,
  });

  final String label;
  final double latitude;
  final double longitude;
  final double? ellipsoidHeight;
  final double horizontalAccuracy;
  final FixQuality fix;
  final int satellites;
  final double? hdop;
  final double? correctionAge;
  final int readings;
  final DateTime observedAt;

  GeoPoint get position => GeoPoint(latitude, longitude, ellipsoidHeight ?? 0);

  factory SurveyPoint.fromJson(Map<String, dynamic> j) => SurveyPoint(
        label: j['label'] as String,
        latitude: (j['latitude'] as num).toDouble(),
        longitude: (j['longitude'] as num).toDouble(),
        ellipsoidHeight: (j['ellipsoidHeight'] as num?)?.toDouble(),
        horizontalAccuracy: (j['horizontalAccuracy'] as num).toDouble(),
        fix: FixQuality.parse(j['fix'] as String),
        satellites: j['satellites'] as int,
        hdop: (j['hdop'] as num?)?.toDouble(),
        correctionAge: (j['correctionAge'] as num?)?.toDouble(),
        readings: j['readings'] as int,
        observedAt: DateTime.parse(j['observedAt'] as String),
      );

  Map<String, dynamic> toJson() => {
        'label': label,
        'latitude': latitude,
        'longitude': longitude,
        'ellipsoidHeight': ellipsoidHeight,
        'horizontalAccuracy': horizontalAccuracy,
        'fix': fix.apiName,
        'satellites': satellites,
        'hdop': hdop,
        'correctionAge': correctionAge,
        'readings': readings,
        'observedAt': observedAt.toUtc().toIso8601String(),
      };
}

/// A survey being captured, or captured and not yet sent. Its JSON is what the API takes.
class SurveyDraft {
  const SurveyDraft({
    required this.id,
    required this.method,
    this.receiver,
    this.correctionSource,
    this.antennaHeight,
    this.points = const [],
    this.closingCheck,
  });

  final String id;
  final SurveyMethod method;
  final String? receiver;
  final String? correctionSource;
  final double? antennaHeight;
  final List<SurveyPoint> points;
  final SurveyPoint? closingCheck;

  List<GeoPoint> get positions => [for (final p in points) p.position];
  bool get needsClosingCheck => method != SurveyMethod.phoneGps;

  SurveyDraft withPoint(SurveyPoint p) => _with(points: [...points, p]);
  SurveyDraft withoutLastPoint() => _with(points: points.sublist(0, points.length - 1));
  SurveyDraft withClosingCheck(SurveyPoint? p) => _with(points: points, closingCheck: p);
  SurveyDraft withCorrectionSource(String? source) => SurveyDraft(
      id: id, method: method, receiver: receiver, correctionSource: source ?? correctionSource, antennaHeight: antennaHeight, points: points, closingCheck: closingCheck);

  /// Changing the beacons makes an earlier closing check meaningless, so it goes unless given again.
  SurveyDraft _with({required List<SurveyPoint> points, SurveyPoint? closingCheck}) => SurveyDraft(
      id: id, method: method, receiver: receiver, correctionSource: correctionSource, antennaHeight: antennaHeight, points: points, closingCheck: closingCheck);

  factory SurveyDraft.fromJson(Map<String, dynamic> j) => SurveyDraft(
        id: j['id'] as String,
        method: SurveyMethod.parse(j['method'] as String),
        receiver: j['receiver'] as String?,
        correctionSource: j['correctionSource'] as String?,
        antennaHeight: (j['antennaHeight'] as num?)?.toDouble(),
        points: [for (final p in j['points'] as List) SurveyPoint.fromJson(p as Map<String, dynamic>)],
        closingCheck: j['closingCheck'] == null ? null : SurveyPoint.fromJson(j['closingCheck'] as Map<String, dynamic>),
      );

  Map<String, dynamic> toJson() => {
        'id': id,
        'method': method.apiName,
        'receiver': receiver,
        'correctionSource': correctionSource,
        'antennaHeight': antennaHeight,
        'points': [for (final p in points) p.toJson()],
        'closingCheck': closingCheck?.toJson(),
      };
}
