import 'geodesy.dart';

/// How a position was worked out. Names match the API; numbers are the NMEA GGA quality.
enum FixQuality {
  none('None', 'No position'),
  autonomous('Autonomous', 'GPS only'),
  differential('Differential', 'Differential'),
  rtkFixed('RtkFixed', 'RTK fixed'),
  rtkFloat('RtkFloat', 'RTK float');

  const FixQuality(this.apiName, this.label);
  final String apiName;
  final String label;

  static FixQuality fromGga(int code) => switch (code) {
        1 || 3 => autonomous,
        2 => differential,
        4 => rtkFixed,
        5 => rtkFloat,
        _ => none, // Includes 6 estimated, 7 typed in by hand and 8 simulated.
      };

  static FixQuality parse(String name) => values.firstWhere((q) => q.apiName == name, orElse: () => none);
}

/// One position reading from a phone or a survey receiver.
class GnssFix {
  const GnssFix({
    required this.latitude,
    required this.longitude,
    required this.quality,
    required this.receivedAt,
    this.ellipsoidHeight,
    this.horizontalAccuracy,
    this.satellites = 0,
    this.hdop,
    this.correctionAge,
    this.isCoarse = false,
    this.isMocked = false,
  });

  final double latitude;
  final double longitude;
  final double? ellipsoidHeight;
  final FixQuality quality;

  /// One sigma, in metres. Null when the receiver doesn't say.
  final double? horizontalAccuracy;
  final int satellites;
  final double? hdop;

  /// Seconds since the corrections in use were made.
  final double? correctionAge;
  final DateTime receivedAt;

  /// The receiver rounds its positions to a centimetre or worse in the data it sends.
  final bool isCoarse;

  /// The position came from a fake-location app.
  final bool isMocked;

  GeoPoint get position => GeoPoint(latitude, longitude, ellipsoidHeight ?? 0);
}
