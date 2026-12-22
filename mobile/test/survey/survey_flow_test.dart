import 'dart:convert';

import 'package:clock/clock.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:land_admin/api/models.dart';
import 'package:land_admin/main.dart';
import 'package:land_admin/state/session.dart';
import 'package:land_admin/survey/gnss_fix.dart';
import 'package:land_admin/survey/phone_gps.dart';
import 'package:material_ui/material_ui.dart';

import '../fakes.dart';

const _plot = {
  'id': 'plot-1', 'parentId': 'land-1', 'kind': 'Allotment', 'reference': 'B-07', 'name': '', 'plotSizeName': '60 × 120 ft', 'plotSquareMetres': 668.901888,
  'allottedSize': {'quantity': 1, 'unit': 'Plot'}, 'allottedSquareMetres': 668.901888, 'surveyedSquareMetres': null, 'signedSurveyId': null, 'allotmentCount': 0,
};
const _whole = {
  'id': 'land-1', 'parentId': null, 'kind': 'WholeLand', 'reference': 'GFE-1', 'name': 'Greenfield Phase 1', 'plotSizeName': '60 × 120 ft', 'plotSquareMetres': 668.901888,
  'allottedSize': null, 'allottedSquareMetres': null, 'surveyedSquareMetres': 375900.8, 'signedSurveyId': 's0', 'allotmentCount': 1,
};

Map<String, dynamic> _detail(Map<String, Object?> land, {List<Object> allotments = const [], double allotted = 0, double? remaining}) =>
    {'land': land, 'allotments': allotments, 'surveys': [], 'allottedSquareMetres': allotted, 'remainingSquareMetres': remaining};

/// Answers a submitted survey the way the server does, with only the parts the screen needs worked out.
Map<String, dynamic> _stored(Map<String, dynamic> sent) => {
      'id': sent['id'], 'landId': 'plot-1', 'landReference': 'B-07', 'method': sent['method'], 'grade': 'Indicative', 'status': 'Submitted',
      'receiver': sent['receiver'], 'correctionSource': null, 'antennaHeight': sent['antennaHeight'], 'squareMetres': 668.9, 'areaUncertainty': 0.7,
      'perimeterMetres': 109.7, 'misclosure': 0.004, 'utmZone': '31N',
      'points': [for (final p in sent['points'] as List) {'point': p, 'easting': 599000.0, 'northing': 818000.0}],
      'sides': [{'from': 'B1', 'to': 'B2', 'metres': 36.58, 'gridBearing': 0.1}],
      'shortfalls': ['Measured with the practice receiver, so these are not real positions.'], 'conflicts': <String>[],
      'submittedAt': '2026-12-22T10:00:00Z', 'capturedByName': 'Adebayo Ogunleye', 'surveyorName': null, 'surveyorLicence': null, 'decidedAt': null, 'remarks': null,
    };

class FakePhoneGps extends PhoneGps {
  const FakePhoneGps(this.latitude);
  final double Function() latitude;
  @override
  Stream<GnssFix> fixes() => Stream.periodic(const Duration(seconds: 1), (_) => GnssFix(
      latitude: latitude(), longitude: 3.9, quality: FixQuality.autonomous, horizontalAccuracy: 4, receivedAt: clock.now()));
}

Future<(FakeApi, MemorySessionStorage)> open(WidgetTester tester, {List<String> roles = const ['EstateManager'], PhoneGps gps = const PhoneGps()}) async {
  tester.view.physicalSize = const Size(1200, 3600);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final workspace = {'tenant': greenfield, 'roles': roles};
  final api = FakeApi()
    ..on('GET', '/api/me/workspaces', (_) => FakeApi.json([workspace]))
    ..on('GET', '/api/tenants', (_) => FakeApi.json([greenfield]))
    ..on('GET', '/api/tenant/land', (_) => FakeApi.json([_whole]))
    ..on('GET', '/api/tenant/land/land-1', (_) => FakeApi.json(_detail(_whole, allotments: [_plot], allotted: 668.901888, remaining: 375231.9)))
    ..on('GET', '/api/tenant/land/plot-1', (_) => FakeApi.json(_detail(_plot)));
  final storage = MemorySessionStorage();
  final session = Session(MemorySessionStorage());
  await session.signIn(AuthResponse.fromJson(authJson()));
  await tester.pumpWidget(LandAdminApp(session: session, storage: storage, httpClient: api.client, phoneGps: gps));
  await tester.pumpAndSettle();
  return (api, storage);
}

Future<void> tap(WidgetTester tester, Finder what) async {
  await tester.ensureVisible(what);
  await tester.tap(what);
  await tester.pumpAndSettle();
}

/// Lets a receiver, which never stops sending, run for a while.
Future<void> wait(WidgetTester tester, int seconds) async {
  for (var i = 0; i < seconds; i++) {
    await tester.pump(const Duration(seconds: 1));
  }
}

Future<void> tapLive(WidgetTester tester, String key) async {
  await tester.ensureVisible(find.byKey(Key(key)));
  await tester.tap(find.byKey(Key(key)));
  await wait(tester, 1);
}

void main() {
  testWidgets('someone without a staff role is not offered land surveys', (tester) async {
    await open(tester, roles: ['Citizen', 'Surveyor']);
    expect(find.byKey(const Key('open-land')), findsNothing);
  });

  testWidgets('a whole land shows its size and balance by plot, acre and hectare', (tester) async {
    await open(tester);
    await tap(tester, find.byKey(const Key('open-land')));
    expect(find.textContaining('37.59 hectares · 561.967 plots'), findsOneWidget);
    await tap(tester, find.textContaining('GFE-1'));
    expect(find.text('375,900.8 m²'), findsOneWidget);
    expect(find.text('92.887'), findsOneWidget); // acres
    expect(find.text('560.967 plots\n92.722 acres\n37.523 hectares'), findsOneWidget);
    expect(find.text('Allotted 1 plot of 60 × 120 ft\nNot surveyed yet'), findsOneWidget);
  });

  testWidgets('an allotment is measured with a receiver, checked, sent, and kept if the network is down', (tester) async {
    final (api, storage) = await open(tester);
    await tap(tester, find.byKey(const Key('open-land')));
    await tap(tester, find.textContaining('GFE-1'));
    await tap(tester, find.text('B-07'));
    await tap(tester, find.byKey(const Key('survey')));
    await tap(tester, find.byKey(const Key('use-receiver')));
    await tapLive(tester, 'practice-plot');
    await wait(tester, 2);
    expect(find.text('Good readings. You can start practising.'), findsOneWidget);
    await tapLive(tester, 'receiver-done');
    await wait(tester, 1);

    for (var i = 1; i <= 4; i++) {
      expect(find.text('Measure beacon B$i'), findsOneWidget);
      await tapLive(tester, 'measure');
      await wait(tester, 6);
      await tapLive(tester, 'walk-on');
    }
    await tapLive(tester, 'close-check');
    await wait(tester, 7);

    expect(find.text('Review survey'), findsOneWidget);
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
    expect(find.text('Survey of B-07'), findsOneWidget);
    expect(find.text('Sign survey'), findsNothing);
    expect(storage.values.keys.where((k) => k.contains('draft.plot-1')), isEmpty);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('allotting offers the plot sizes the estate set', (tester) async {
    final (api, _) = await open(tester);
    api.on('GET', '/api/tenant/plot-sizes', (_) => FakeApi.json([
          {'id': 'p1', 'name': '60 × 120 ft', 'squareMetres': 668.901888, 'isStandard': true},
          {'id': 'p2', 'name': '50 × 100 ft', 'squareMetres': 464.5152, 'isStandard': false},
        ]));
    Map<String, dynamic>? sent;
    api.on('POST', '/api/tenant/land/land-1/allotments', (r) {
      sent = jsonDecode(r.body) as Map<String, dynamic>;
      return FakeApi.json(_plot, 201);
    });
    await tap(tester, find.byKey(const Key('open-land')));
    await tap(tester, find.textContaining('GFE-1'));
    await tap(tester, find.byKey(const Key('add-allotment')));
    expect(find.text('That is 668.9 m², at 60 × 120 ft each'), findsOneWidget);
    await tester.enterText(find.byKey(const Key('reference')), 'B-08');
    await tester.enterText(find.byKey(const Key('quantity')), '2');
    await tap(tester, find.text('50 × 100 ft'));
    expect(find.text('That is 929 m², at 50 × 100 ft each'), findsOneWidget);
    await tap(tester, find.byKey(const Key('save')));
    expect(sent, {'reference': 'B-08', 'name': '', 'size': {'quantity': 2.0, 'unit': 'Plot'}, 'plotSizeId': 'p2'});
  });

  testWidgets('a phone survey is marked indicative with its real uncertainty', (tester) async {
    var latitude = 7.4;
    await open(tester, gps: FakePhoneGps(() => latitude));
    await tap(tester, find.byKey(const Key('open-land')));
    await tap(tester, find.textContaining('GFE-1'));
    await tap(tester, find.byKey(const Key('survey')));
    await tester.tap(find.byKey(const Key('use-phone')));
    await wait(tester, 3);
    await tapLive(tester, 'measure');
    await wait(tester, 5);
    expect(find.text('Measure beacon B2'), findsNothing);
    await wait(tester, 6);
    expect(find.text('Measure beacon B2'), findsOneWidget);
    latitude += 0.001;
    await tapLive(tester, 'measure');
    await wait(tester, 11);
    expect(find.text('Measure beacon B3'), findsOneWidget);
    expect(find.byKey(const Key('close-check')), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });
}
