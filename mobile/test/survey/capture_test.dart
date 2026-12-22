import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:land_admin/survey/gnss_fix.dart';
import 'package:land_admin/survey/nmea.dart';
import 'package:land_admin/survey/point_averager.dart';
import 'package:land_admin/survey/survey_draft.dart';

const _gga = 'GNGGA,101500.00,0724.0000000,N,00354.0000000,E,4,24,0.6,212.000,M,23.000,M,1.0,0001';
const _gst = 'GNGST,101500.00,0.012,0.009,0.008,20.0,0.006,0.008,0.017';

final _t0 = DateTime.utc(2026, 12, 22, 10);

GnssFix rtk({double lat = 7.4, FixQuality quality = FixQuality.rtkFixed, double? accuracy = 0.01, int second = 0, double? age = 1, bool coarse = false, double? height}) =>
    GnssFix(latitude: lat, longitude: 3.9, quality: quality, horizontalAccuracy: accuracy, satellites: 20, hdop: 0.7, correctionAge: age,
        isCoarse: coarse, ellipsoidHeight: height, receivedAt: _t0.add(Duration(seconds: second)));

void main() {
  group('receiver data', () {
    test('GGA and GST of the same moment make one fix', () {
      final fixes = NmeaReader().add(ascii.encode(NmeaReader.frame(_gga) + NmeaReader.frame(_gst)));
      final f = fixes.single;
      expect([f.latitude, f.longitude], [closeTo(7.4, 1e-12), closeTo(3.9, 1e-12)]);
      expect(f.quality, FixQuality.rtkFixed);
      expect(f.horizontalAccuracy, closeTo(0.01, 1e-9));
      expect(f.ellipsoidHeight, 235);
      expect((f.satellites, f.hdop, f.correctionAge, f.isCoarse), (24, 0.6, 1.0, false));
    });

    test('a published checksum example is accepted and a damaged one is not', () {
      // The widely quoted GGA example.
      const s = r'$GPGGA,123519,4807.038,N,01131.000,E,1,08,0.9,545.4,M,46.9,M,,*47';
      final next = NmeaReader.frame(_gga);
      expect(NmeaReader().add(ascii.encode('$s\r\n$next')).single.latitude, closeTo(48.1173, 1e-9));
      expect(NmeaReader().add(ascii.encode('${s.replaceFirst('4807', '4817')}\r\n$next')), isEmpty);
    });

    test('bytes may be split anywhere and mixed with binary data', () {
      final reader = NmeaReader();
      final bytes = [0xD3, 0x00, 0x13, 0x24, 0xFF, ...ascii.encode(NmeaReader.frame(_gst)), 0xD3, 0x24, 0x01, ...ascii.encode(NmeaReader.frame(_gga))];
      final fixes = [for (final b in bytes) ...reader.add([b])];
      expect(fixes.single.horizontalAccuracy, closeTo(0.01, 1e-9));
    });

    test('no position, rounding and southern and western sides are read correctly', () {
      GnssFix read(String body) => NmeaReader().add(ascii.encode(NmeaReader.frame(body) + NmeaReader.frame(_gst))).single;
      expect(read('GNGGA,101500.00,,,,,0,03,,,M,,M,,').quality, FixQuality.none);
      final f = read('GNGGA,101500.00,0724.00000,S,00354.00000,W,5,24,0.6,212.0,M,23.0,M,1.0,0001');
      expect([f.latitude, f.longitude, f.isCoarse, f.quality], [closeTo(-7.4, 1e-12), closeTo(-3.9, 1e-12), true, FixQuality.rtkFloat]);
      // Typed-in and simulated positions are not positions.
      expect(read(_gga.replaceFirst(',4,24', ',8,24')).quality, FixQuality.none);
    });
  });

  group('capturing a beacon', () {
    test('five steady fixed readings make a point at ground height', () {
      final a = PointAverager(SurveyMethod.rtkReceiver, antennaHeight: 2);
      for (var i = 0; i < 5; i++) {
        expect(a.isDone, isFalse);
        a.add(rtk(second: i, lat: 7.4 + (i - 2) * 1e-8, height: 237));
      }
      expect(a.isDone, isTrue);
      final p = a.toPoint('B1');
      expect(p.latitude, closeTo(7.4, 1e-12));
      expect(p.ellipsoidHeight, 235);
      expect((p.readings, p.fix), (5, FixQuality.rtkFixed));
    });

    test('a receiver sending ten readings a second still needs a few seconds', () {
      final a = PointAverager(SurveyMethod.rtkReceiver);
      for (var i = 0; i < 9; i++) {
        a.add(rtk());
      }
      expect(a.isDone, isFalse);
      a.add(rtk(second: 4));
      expect(a.isDone, isTrue);
    });

    test('losing the fix starts again', () {
      final a = PointAverager(SurveyMethod.rtkReceiver);
      for (var i = 0; i < 4; i++) {
        a.add(rtk(second: i));
      }
      a.add(rtk(second: 4, quality: FixQuality.rtkFloat));
      expect((a.count, a.problem), (0, 'RTK float. Wait for fixed.'));
    });

    test('moving the pole starts again', () {
      final a = PointAverager(SurveyMethod.rtkReceiver)
        ..add(rtk())
        ..add(rtk(second: 1, lat: 7.4 + 1e-6)); // 11 cm
      expect((a.count, a.problem), (1, 'The pole moved. Hold it steady on the beacon.'));
    });

    test('readings that are not good enough say why', () {
      String? why(GnssFix f) => (PointAverager(SurveyMethod.rtkReceiver)..add(f)).problem;
      expect(why(rtk(accuracy: null)), contains('GST'));
      expect(why(rtk(accuracy: 0.08)), contains('8.0 cm'));
      expect(why(rtk(coarse: true)), contains('high-precision'));
      expect(why(rtk(age: 60)), contains('Corrections'));
      expect(why(rtk()), isNull);
    });

    test('phone readings keep the phone\'s own accuracy after averaging', () {
      final a = PointAverager(SurveyMethod.phoneGps);
      for (var i = 0; i < 10; i++) {
        a.add(rtk(quality: FixQuality.autonomous, accuracy: 4, second: i));
      }
      expect(a.isDone, isTrue);
      expect(a.toPoint('B1').horizontalAccuracy, 4);
      expect((PointAverager(SurveyMethod.phoneGps)..add(rtk(quality: FixQuality.autonomous, accuracy: 40))).problem, contains('40 m'));
    });
  });

  test('changing the beacons drops the closing check, and a draft survives saving', () {
    final a = PointAverager(SurveyMethod.rtkReceiver);
    for (var i = 0; i < 5; i++) {
      a.add(rtk(second: i));
    }
    final p = a.toPoint('B1');
    final d = const SurveyDraft(id: 'x', method: SurveyMethod.rtkReceiver, receiver: 'R', antennaHeight: 1.8).withPoint(p).withPoint(p).withPoint(p).withClosingCheck(p);
    expect(SurveyDraft.fromJson(jsonDecode(jsonEncode(d.toJson())) as Map<String, dynamic>).toJson(), d.toJson());
    expect(d.withoutLastPoint().closingCheck, isNull);
    expect(d.withPoint(p).closingCheck, isNull);
  });
}
