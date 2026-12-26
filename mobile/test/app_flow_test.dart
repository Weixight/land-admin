import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:land_admin/main.dart';
import 'package:land_admin/state/session.dart';
import 'package:land_admin/widgets/estate_map.dart';
import 'package:material_ui/material_ui.dart';

import 'fakes.dart';

/// Taps the middle of a plot on the map. The fake land is 40 m square: A1 is its west half and A2 its east half.
Future<void> tapPlot(WidgetTester tester, {required bool east}) async {
  final map = tester.getRect(find.byType(EstateMapView));
  await tester.tapAt(map.center + Offset(east ? 40 : -40, 0));
  await tester.pumpAndSettle();
}

Map<String, dynamic> body(http.Request r) => jsonDecode(r.body) as Map<String, dynamic>;

void main() {
  Future<void> signIn(WidgetTester tester, FakeApi api, String password) async {
    await tester.pumpWidget(LandAdminApp(session: Session(MemorySessionStorage()), storage: MemorySessionStorage(), httpClient: api.client));
    await tester.pumpAndSettle();
    await tester.enterText(byKey('email'), 'ade@example.com');
    await tester.enterText(byKey('password'), password);
    await tap(tester, byKey('sign-in'));
  }

  testWidgets('signing in opens the estate on its map', (tester) async {
    await signIn(tester, estateApi(), 'Password123');
    expect(find.byType(EstateMapView), findsOneWidget);
    expect(find.text('Palm Court'), findsWidgets);
    expect(byKey('tab-3'), findsOneWidget);
  });

  testWidgets('a wrong password shows the reason and stays on sign in', (tester) async {
    final api = FakeApi()..on('POST', '/api/auth/login', (_) => FakeApi.json({'title': 'Sign-in failed', 'detail': 'That email and password do not match an account.'}, 401));
    await signIn(tester, api, 'wrong');
    expect(find.text('That email and password do not match an account.'), findsOneWidget);
  });

  testWidgets('a surveyor sees land and surveys, but no payments or subscribers', (tester) async {
    final api = estateApi(roles: ['SurveyOfficer']);
    await openApp(tester, api);
    expect(byKey('tab-1'), findsOneWidget);
    expect(byKey('tab-2'), findsNothing);
    expect(byKey('tab-3'), findsNothing);
    await tapPlot(tester, east: true);
    expect(byKey('measure-plot'), findsOneWidget);
    expect(byKey('allot'), findsNothing);
    expect(api.requests.where((r) => r.url.path.contains('sales') || r.url.path.contains('allocations')), isEmpty);
  });

  testWidgets('tapping a plot shows who holds it, and never the last plot\'s money', (tester) async {
    await openApp(tester, estateApi());
    await tapPlot(tester, east: false);
    expect(find.text('A1'), findsOneWidget);
    expect(find.text('₦1,200,000 left'), findsOneWidget);
    expect(byKey('allot'), findsNothing);
    await tapPlot(tester, east: true);
    expect(find.text('A2'), findsOneWidget);
    expect(find.text('Bello Sample'), findsNothing);
    expect(byKey('pay'), findsNothing);
    expect(byKey('allot'), findsOneWidget);
  });

  testWidgets('a free plot is allotted to a new subscriber on a payment plan', (tester) async {
    Map<String, dynamic>? person, sale;
    final api = estateApi()
      ..on('POST', '/api/tenant/subscribers', (r) {
        person = body(r);
        return FakeApi.json({'id': 'su-2', 'name': 'Ngozi Sample', 'phone': '+2348000000009', 'email': null, 'address': null, 'nextOfKinName': null, 'nextOfKinPhone': null, 'parcelCount': 0, 'squareMetres': 0, 'balance': 0, 'overdue': 0}, 201);
      })
      ..on('POST', '/api/tenant/allocations', (r) {
        sale = body(r);
        return FakeApi.json(allocation, 201);
      });
    await openApp(tester, api);
    await tapPlot(tester, east: true);
    await tap(tester, byKey('allot'));
    await tap(tester, byKey('save'));
    expect(find.text('Enter the subscriber\'s name.'), findsOneWidget);
    await tester.enterText(byKey('name'), 'Ngozi Sample');
    await tester.enterText(byKey('phone'), '08000000009');
    await tester.enterText(byKey('price'), '3,000,000');
    await tap(tester, find.text('In monthly payments'));
    await tester.enterText(byKey('first'), '600000');
    await tester.enterText(byKey('months'), '6');
    await tap(tester, byKey('save'));
    expect(person, containsPair('name', 'Ngozi Sample'));
    expect(sale, {'subscriberId': 'su-2', 'parcels': [{'landId': 'plot-2', 'price': 3000000.0}], 'months': 6, 'firstPayment': 600000.0});
    // Reserved only: allotting land that isn't paid for is a separate choice.
    expect(api.requests.where((r) => r.url.path.endsWith('/allot')), isEmpty);
  });

  testWidgets('a payment by someone else keeps their details, and a repeat of a reference must be confirmed', (tester) async {
    final sent = <Map<String, dynamic>>[];
    final api = estateApi()
      ..on('POST', '/api/tenant/allocations/al-1/payments', (r) {
        sent.add(body(r));
        return sent.last['allowRepeatedReference'] == true
            ? FakeApi.json(payment, 201)
            : FakeApi.json({'title': 'Conflict', 'detail': 'Reference TRF-778 is already on another payment.'}, 409);
      });
    await openApp(tester, api);
    await tapPlot(tester, east: false);
    await tap(tester, byKey('pay'));
    expect(find.text('₦1,200,000'), findsWidgets);
    await tap(tester, find.text('Someone else paid'));
    await tester.enterText(byKey('payer'), 'Sade Sample');
    await tester.enterText(byKey('amount'), '200,000');
    await tester.enterText(byKey('reference'), 'TRF-778');
    await tap(tester, byKey('save'));
    expect(find.textContaining('already on another payment'), findsOneWidget);
    await tap(tester, find.text('This reference covers more than one allocation'));
    await tap(tester, byKey('save'));
    expect(sent, hasLength(2));
    expect(sent[1]['id'], sent[0]['id']);
    expect(sent[1], containsPair('amount', 200000.0));
    expect(sent[1], containsPair('reference', 'TRF-778'));
    expect(sent[1]['payer'], {'name': 'Sade Sample', 'phone': null, 'relationship': 'Spouse', 'bank': null});
    expect(byKey('save'), findsNothing);
  });

  testWidgets('the payments list opens a payment\'s payer and reference', (tester) async {
    await openApp(tester, estateApi());
    await tap(tester, byKey('tab-2'));
    await tap(tester, find.text('Sade Sample'));
    expect(find.text('TRF-778'), findsOneWidget);
    expect(find.text('First Bank'), findsOneWidget);
    expect(find.text('Spouse'), findsOneWidget);
  });

  testWidgets('someone who works for no estate sees only their own land', (tester) async {
    final api = FakeApi()
      ..on('GET', '/api/me/workspaces', (_) => FakeApi.json([]))
      ..on('GET', '/api/me/estates', (_) => FakeApi.json([]));
    await openApp(tester, api);
    expect(byKey('tab-0'), findsNothing);
    expect(api.requests.where((r) => r.url.path.startsWith('/api/tenant/')), isEmpty);
  });

  testWidgets('small phones and large text fit', (tester) async {
    tester.platformDispatcher.textScaleFactorTestValue = 1.5;
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await openApp(tester, estateApi(), size: const Size(340, 640));
    for (final tab in ['tab-1', 'tab-2', 'tab-3']) {
      await tap(tester, byKey(tab));
    }
    await tap(tester, byKey('tab-2'));
    await tap(tester, byKey('record'));
    expect(tester.takeException(), isNull);
  });
}
