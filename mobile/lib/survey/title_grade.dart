import 'geodesy.dart';
import 'gnss_fix.dart';
import 'survey_draft.dart';

/// The limits for a title-grade survey. The server decides (LandAdmin.Domain/Land/TitleGradeRules.cs); these copies
/// let the app hold a reading back in the field, while the surveyor is still on the beacon.
abstract final class TitleGrade {
  static const maxAccuracy = 0.03;
  static const maxMisclosure = 0.05;
  static const maxCorrectionAge = 10.0;
  static const maxHdop = 4.0;
  static const minSatellites = 5;
  static const minReadings = 5;

  /// What is stopping this reading from being title-grade, or null when nothing is.
  static String? problemWith(GnssFix fix) {
    if (fix.quality != FixQuality.rtkFixed) {
      return fix.quality == FixQuality.rtkFloat ? 'RTK float. Wait for fixed.' : 'No RTK fix yet. Check the corrections.';
    }
    if (fix.isCoarse) return 'The receiver is rounding its positions. Turn on high-precision NMEA in its settings.';
    final accuracy = fix.horizontalAccuracy;
    if (accuracy == null) return 'The receiver is not sending its accuracy. Turn on the GST message in its settings.';
    if (accuracy > maxAccuracy) return 'Accuracy is ${(accuracy * 100).toStringAsFixed(1)} cm. It must be 3 cm or better.';
    if (fix.satellites < minSatellites) return 'Too few satellites. Move away from trees and walls.';
    if ((fix.hdop ?? 0) > maxHdop) return 'Satellites are poorly spread. Wait a few minutes.';
    if ((fix.correctionAge ?? double.infinity) > maxCorrectionAge) return 'Corrections are missing or too old.';
    return null;
  }

  /// Gap between the first beacon and the same beacon measured again, in metres.
  static double? misclosure(SurveyDraft d) => d.closingCheck == null || d.points.length < 3
      ? null
      : BoundaryFigure(d.positions).distanceFromStart(d.closingCheck!.position);
}
