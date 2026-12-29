import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:http/http.dart' as http;
import 'package:land_admin/widgets/photo.dart';
import 'package:material_ui/material_ui.dart';

import '../fakes.dart';

/// Answers a submitted survey the way the server does, with only the parts the screen needs worked out.
Map<String, dynamic> _stored(Map<String, dynamic> sent) => {
      'id': sent['id'], 'landId': 'plot-1', 'landReference': 'PC-A-001', 'method': sent['method'], 'grade': 'Indicative', 'status': 'Submitted',
      'receiver': sent['receiver'], 'correctionSource': null, 'antennaHeight': sent['antennaHeight'], 'squareMetres': 668.9, 'areaUncertainty': 0.7,
      'perimeterMetres': 109.7, 'misclosure': 0.004, 'utmZone': '31N',
      'points': [for (final p in sent['points'] as List) {'point': p, 'easting': 599000.0, 'northing': 818000.0}],
      'sides': [{'from': '1', 'to': '2', 'metres': 36.58, 'gridBearing': 0.1}],
      'shortfalls': ['Measured with the practice receiver, so these are not real positions.'], 'conflicts': <String>[],
      'submittedAt': '2026-12-22T10:00:00Z', 'capturedByName': 'Adebayo Ogunleye', 'surveyorName': null, 'surveyorLicence': null, 'decidedAt': null, 'remarks': null,
    };

class FakePhotos extends PhotoPicker {
  const FakePhotos(this.bytes);
  final Uint8List bytes;
  @override
  Future<Photo?> pick({required bool camera}) async => (bytes: bytes, name: 'plan.png');
}

/// Lets a receiver, which never stops sending, run for a while.
Future<void> wait(WidgetTester tester, int seconds) async {
  for (var i = 0; i < seconds; i++) {
    await tester.pump(const Duration(seconds: 1));
  }
}

Future<void> tapLive(WidgetTester tester, String key) async {
  await tester.ensureVisible(byKey(key));
  await tester.tap(byKey(key));
  await wait(tester, 1);
}

void go(WidgetTester tester, String path) => GoRouter.of(tester.element(find.byType(Scaffold).last)).go(path);

void main() {
  testWidgets('a plot is measured with a receiver, checked, sent, and kept if the network is down', (tester) async {
    final api = estateApi()
      ..on('GET', '/api/tenant/land/plot-1/corners', (_) => FakeApi.json({'source': 'Layout', 'corners': [for (var i = 1; i <= 4; i++) {'label': '$i', 'latitude': 7.4, 'longitude': 3.9}]}));
    final storage = await openApp(tester, api);
    go(tester, '/land?estate=land-1&plot=plot-1');
    await tester.pumpAndSettle();
    await tap(tester, byKey('measure-plot'));
    await tapLive(tester, 'practice-plot');
    await wait(tester, 2);
    expect(find.text('Good readings. You can start practising.'), findsOneWidget);
    await tapLive(tester, 'receiver-done');
    await wait(tester, 1);

    for (var i = 1; i <= 4; i++) {
      expect(find.text('Save corner $i'), findsOneWidget);
      await tapLive(tester, 'measure');
      await wait(tester, 6);
      await tapLive(tester, 'walk-on');
    }
    expect(find.text('4 of 4'), findsOneWidget);
    await tapLive(tester, 'close-check');
    await wait(tester, 7);

    expect(find.text('Closing check'), findsOneWidget);
    final measured = tester.widgetList<Text>(find.textContaining(' m²')).map((t) => t.data!).first;
    expect(double.parse(measured.split(' ').first), closeTo(668.9, 2));

    // No network yet: the survey stays on the phone.
    api.on('POST', '/api/tenant/land/plot-1/surveys', (_) => throw http.ClientException('offline'));
    await tapLive(tester, 'send');
    expect(find.textContaining('safe on this phone'), findsOneWidget);
    expect(storage.values.keys.where((k) => k.contains('draft.plot-1')), hasLength(1));

    Map<String, dynamic>? sent;
    api.on('POST', '/api/tenant/land/plot-1/surveys', (r) {
      sent = jsonDecode(r.body) as Map<String, dynamic>;
      api.on('GET', '/api/tenant/surveys/${sent!['id']}', (_) => FakeApi.json(_stored(sent!)));
      return FakeApi.json(_stored(sent!));
    });
    await tapLive(tester, 'send');
    await wait(tester, 2);

    expect(sent!['method'], 'Practice');
    expect(sent!['points'], hasLength(4));
    expect(sent!['closingCheck'], isNotNull);
    expect((sent!['points'] as List).first, containsPair('fix', 'RtkFixed'));
    expect(find.text('Survey of Plot A1'), findsOneWidget);
    expect(byKey('sign'), findsNothing);
    expect(storage.values.keys.where((k) => k.contains('draft.plot-1')), isEmpty);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a phone survey takes longer per corner and is never offered for signing', (tester) async {
    var latitude = 7.4;
    await openApp(tester, estateApi(), gps: FakePhoneGps(() => latitude));
    await tap(tester, byKey('tab-1'));
    await tap(tester, byKey('measure-whole'));
    await tap(tester, byKey('use-phone'));
    await tester.tap(byKey('receiver-done'));
    await wait(tester, 3);
    expect(find.textContaining('only a guide to size'), findsOneWidget);
    await tapLive(tester, 'measure');
    await wait(tester, 5);
    expect(find.text('Save corner 2'), findsNothing);
    await wait(tester, 6);
    expect(find.text('Save corner 2'), findsOneWidget);
    latitude += 0.001;
    await tapLive(tester, 'measure');
    await wait(tester, 11);
    expect(find.text('Save corner 3'), findsOneWidget);
    expect(byKey('close-check'), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('leaving a survey keeps its corners to carry on later', (tester) async {
    final storage = await openApp(tester, estateApi(), gps: FakePhoneGps(() => 7.4));
    await tap(tester, byKey('tab-1'));
    await tap(tester, byKey('measure-whole'));
    await tap(tester, byKey('use-phone'));
    await tester.tap(byKey('receiver-done'));
    await wait(tester, 3);
    await tapLive(tester, 'measure');
    await wait(tester, 11);
    await tester.tap(find.text('Stop'));
    await wait(tester, 1);
    await tester.tap(byKey('keep'));
    await wait(tester, 2);
    expect(storage.values.keys.where((k) => k.contains('draft.land-1')), hasLength(1));
    expect(find.text('Carry on measuring'), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('phone GPS leads near a corner but never says to place the beacon', (tester) async {
    var latitude = 7.399;
    final api = estateApi()
      ..on('GET', '/api/tenant/land/plot-1/corners',
          (_) => FakeApi.json({'source': 'Survey', 'corners': [for (var i = 0; i < 4; i++) {'label': '${i + 1}', 'latitude': 7.4, 'longitude': 3.9}]}));
    await openApp(tester, api, gps: FakePhoneGps(() => latitude));
    go(tester, '/land?estate=land-1&plot=plot-1');
    await tester.pumpAndSettle();
    await tap(tester, byKey('corners'));
    await tap(tester, byKey('choose-device'));
    await tap(tester, byKey('use-phone'));
    await tester.tap(byKey('receiver-done'));
    await wait(tester, 3);
    expect(find.text('111 m'), findsOneWidget);
    expect(find.textContaining('It is to the north'), findsOneWidget);
    latitude = 7.4;
    await wait(tester, 2);
    expect(find.textContaining('within the phone\'s accuracy'), findsOneWidget);
    expect(find.textContaining('Don\'t place a beacon'), findsOneWidget);
    expect(byKey('placed'), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a photographed plan is scaled by one side and kept as a draft', (tester) async {
    Map<String, dynamic>? saved;
    Map<String, dynamic> plan({double? area}) => {
          'id': 'plan-1', 'landId': 'land-1', 'landReference': 'PC', 'status': 'Imported', 'file': {'contentType': 'image/png'}, 'planNumber': null, 'surveyorName': null, 'surveyedOn': null,
          'statedSquareMetres': null, 'entry': null, 'squareMetres': area, 'blocker': null, 'warnings': <String>[], 'conflicts': <String>[],
        };
    final photo = Uint8List.fromList(File('test/survey/plan.png').readAsBytesSync());
    final api = estateApi()
      ..on('POST', '/api/tenant/files', (_) => FakeApi.json({'id': 'file-1'}, 201))
      ..on('POST', '/api/tenant/land/land-1/plans', (_) => FakeApi.json(plan(), 201))
      ..on('GET', '/api/tenant/plans/plan-1', (_) => FakeApi.json(plan()))
      ..on('GET', '/api/tenant/plans/plan-1/file', (_) => http.Response.bytes(photo, 200, headers: {'content-type': 'image/png'}))
      ..on('POST', '/api/tenant/plans/plan-1/boundary/preview', (_) => FakeApi.json(plan(area: 25200)))
      ..on('PUT', '/api/tenant/plans/plan-1/title', (_) => FakeApi.json(plan()))
      ..on('PUT', '/api/tenant/plans/plan-1/boundary', (r) {
        saved = jsonDecode(r.body) as Map<String, dynamic>;
        return FakeApi.json(plan(area: 25200));
      });
    await openApp(tester, api, photos: FakePhotos(photo));

    // Reading a picture needs real time, unlike the rest of the test.
    Future<void> settle() async {
      for (var i = 0; i < 6; i++) {
        await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 30)));
        await tester.pump(const Duration(milliseconds: 200));
      }
    }

    go(tester, '/plans/new?land=land-1');
    await settle();
    await tester.tap(byKey('take-photo'));
    await settle();
    await tester.tap(byKey('send-plan'));
    await settle();
    await settle();
    expect(find.text('Digitise a paper plan'), findsOneWidget);
    expect(find.textContaining('Enter the distance'), findsOneWidget);
    await tester.enterText(byKey('length'), '120');
    await settle();
    expect(find.text('25,200 m²'), findsOneWidget);
    await tester.tap(byKey('draft'));
    await settle();

    expect(saved!['grid'], 'Local');
    expect(((saved!['trace'] as Map)['corners'] as List), hasLength(4));
    expect((saved!['trace'] as Map)['knownSide'], containsPair('distance', 120.0));
  });
}
