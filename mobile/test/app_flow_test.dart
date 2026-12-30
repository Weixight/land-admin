import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:land_admin/main.dart';
import 'package:land_admin/state/session.dart';
import 'package:land_admin/widgets/estate_map.dart';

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

  testWidgets('signing in opens the day\'s start, and Land opens the map', (tester) async {
    await signIn(tester, estateApi(), 'Password123');
    expect(find.text('Greenfield Estate'), findsOneWidget);
    expect(find.text('₦2.9 million'), findsOneWidget);
    expect(find.text('1 reservation fully paid'), findsOneWidget);
    expect(find.text('Sade Sample'), findsOneWidget);
    await tap(tester, byKey('tab-1'));
    expect(find.byType(EstateMapView), findsOneWidget);
    expect(find.text('Palm Court'), findsWidgets);
    expect(byKey('tab-4'), findsOneWidget);
  });

  testWidgets('a wrong password shows the reason and stays on sign in', (tester) async {
    final api = FakeApi()..on('POST', '/api/auth/login', (_) => FakeApi.json({'title': 'Sign-in failed', 'detail': 'That email and password do not match an account.'}, 401));
    await signIn(tester, api, 'wrong');
    expect(find.text('That email and password do not match an account.'), findsOneWidget);
  });

  testWidgets('a surveyor sees land and surveys, but no payments or subscribers', (tester) async {
    final api = estateApi(roles: ['SurveyOfficer']);
    await openApp(tester, api);
    expect(byKey('tab-2'), findsOneWidget);
    expect(byKey('tab-3'), findsNothing);
    expect(byKey('job-Allot land'), findsNothing);
    expect(byKey('job-Measure land'), findsOneWidget);
    expect(find.textContaining('Received in'), findsNothing);
    await tap(tester, byKey('tab-4'));
    expect(byKey('more-overdue'), findsNothing);
    expect(byKey('more-team'), findsNothing);
    await tap(tester, byKey('tab-1'));
    await tapPlot(tester, east: true);
    expect(byKey('measure-plot'), findsOneWidget);
    expect(byKey('allot'), findsNothing);
    expect(api.requests.where((r) => r.url.path.contains('sales') || r.url.path.contains('allocations')), isEmpty);
  });

  testWidgets('tapping a plot shows who holds it, and never the last plot\'s money', (tester) async {
    await openApp(tester, estateApi());
    await tap(tester, byKey('tab-1'));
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
      ..on('POST', '/api/subscribers', (r) {
        person = body(r);
        return FakeApi.json({'id': 'su-2', 'name': 'Ngozi Sample', 'phone': '+2348000000009', 'email': null, 'address': null, 'nextOfKinName': null, 'nextOfKinPhone': null, 'parcelCount': 0, 'squareMetres': 0, 'balance': 0, 'overdue': 0}, 201);
      })
      ..on('POST', '/api/allocations', (r) {
        sale = body(r);
        return FakeApi.json(allocation, 201);
      });
    await openApp(tester, api);
    await tap(tester, byKey('tab-1'));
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

  testWidgets('a sale names its realtor, at their own rate unless it is changed', (tester) async {
    Map<String, dynamic>? sale;
    final api = estateApi()
      ..on('GET', '/api/subscribers', (_) => FakeApi.json([{'id': 'su-1', 'name': 'Bello Sample', 'phone': '+2348000000002', 'email': null, 'address': null, 'nextOfKinName': null, 'nextOfKinPhone': null, 'parcelCount': 0, 'squareMetres': 0, 'balance': 0, 'overdue': 0}]))
      ..on('POST', '/api/allocations', (r) {
        sale = body(r);
        return FakeApi.json(allocation, 201);
      });
    await openApp(tester, api);
    await tap(tester, byKey('tab-1'));
    await tapPlot(tester, east: true);
    await tap(tester, byKey('allot'));
    await tap(tester, find.text('New subscriber'));
    await tap(tester, find.text('Bello Sample, +2348000000002').last);
    await tester.enterText(byKey('price'), '3,000,000');
    await tap(tester, find.text('None, we sold it ourselves'));
    await tap(tester, find.text('Gbenga Sample, +2348000000021').last);
    expect(find.text('Up to ₦225,000 when the land is fully paid for.'), findsOneWidget);
    await tester.enterText(byKey('commission'), '101');
    await tap(tester, byKey('save'));
    expect(sale, isNull);
    await tester.enterText(byKey('commission'), '5');
    await tap(tester, byKey('save'));
    expect(sale, containsPair('realtorId', 're-1'));
    expect(sale, containsPair('commissionRate', 5.0));
  });

  testWidgets('realtors show what they are owed, and a new one can be added', (tester) async {
    Map<String, dynamic>? added;
    final api = estateApi()
      ..on('POST', '/api/realtors', (r) {
        added = body(r);
        return FakeApi.json(realtor, 201);
      });
    await openApp(tester, api);
    await tap(tester, byKey('tab-4'));
    await tap(tester, byKey('more-realtors'));
    expect(find.text('₦35,000'), findsOneWidget);
    await tap(tester, byKey('add-realtor'));
    await tester.enterText(byKey('name'), 'Halima Sample');
    await tester.enterText(byKey('phone'), '08000000022');
    await tap(tester, byKey('save'));
    expect(added, containsPair('name', 'Halima Sample'));
    await tap(tester, find.text('Gbenga Sample'));
    expect(find.text('Bello Sample'), findsOneWidget);
    expect(find.textContaining('COM-1'), findsOneWidget);
    expect(find.text('7.5%'), findsOneWidget);
  });

  testWidgets('a payment by someone else keeps their details, and a repeat of a reference must be confirmed', (tester) async {
    final sent = <Map<String, dynamic>>[];
    final api = estateApi()
      ..on('POST', '/api/allocations/al-1/payments', (r) {
        sent.add(body(r));
        return sent.last['allowRepeatedReference'] == true
            ? FakeApi.json(payment, 201)
            : FakeApi.json({'title': 'Conflict', 'detail': 'Reference TRF-778 is already on another payment.'}, 409);
      });
    await openApp(tester, api);
    await tap(tester, byKey('tab-1'));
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
    await tap(tester, byKey('tab-3'));
    await tap(tester, find.text('Sade Sample'));
    expect(find.text('TRF-778'), findsOneWidget);
    expect(find.text('First Bank'), findsOneWidget);
    expect(find.text('Spouse'), findsOneWidget);
  });

  testWidgets('someone who does not work for the company sees only their own land', (tester) async {
    final api = FakeApi()
      ..on('GET', '/api/me/workspace', (_) => FakeApi.json(workspace([])))
      ..on('GET', '/api/my-land', (_) => FakeApi.json({'title': 'Not found'}, 404));
    await openApp(tester, api);
    expect(byKey('tab-0'), findsNothing);
    expect(find.textContaining('No land is held for the number'), findsOneWidget);
    expect(api.requests.map((r) => r.url.path).toSet(), {'/api/me/workspace', '/api/my-land'});
  });

  testWidgets('Home leads to what is waiting', (tester) async {
    final api = estateApi();
    await openApp(tester, api);
    await tap(tester, find.text('1 reservation fully paid'));
    expect(find.text('Allocations'), findsOneWidget);
    expect(find.text('60%'), findsOneWidget);
    expect(api.requests.lastWhere((r) => r.url.path.endsWith('/allocations')).url.queryParameters['status'], 'Ready');
    await tap(tester, find.text('Everything else'));
    await tap(tester, byKey('more-allocations'));
    expect(api.requests.lastWhere((r) => r.url.path.endsWith('/allocations')).url.queryParameters['status'], isNull);
    // One of them opens on the map.
    await tap(tester, find.text('Bello Sample'));
    expect(find.text('₦1,200,000 left'), findsOneWidget);
  });

  for (final connected in [false, true]) {
    testWidgets('a late subscriber is reminded ${connected ? 'by SMS' : 'with a message to copy when no SMS service is connected'}', (tester) async {
      var sent = 0;
      String? copied;
      tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, (call) async {
        if (call.method == 'Clipboard.setData') copied = (call.arguments as Map)['text'] as String;
        return null;
      });
      const words = 'Dear Bello Sample, NGN 400,000 is late.';
      Object reminder([String? at]) => {'phone': '+2348000000002', 'message': words, 'canSend': connected, 'remindedAt': at};
      final api = estateApi()
        ..on('GET', '/api/allocations/al-1/reminder', (_) => FakeApi.json(reminder()))
        ..on('POST', '/api/allocations/al-1/reminder', (_) {
          sent++;
          return FakeApi.json(reminder('2026-12-29T10:00:00Z'));
        });
      await openApp(tester, api);
      await tap(tester, byKey('tab-4'));
      await tap(tester, byKey('more-overdue'));
      expect(find.text('33 days late'), findsOneWidget);
      await tap(tester, byKey('remind-al-1'));
      expect(find.text(words), findsOneWidget);
      expect(sent, 0);
      if (connected) {
        await tap(tester, byKey('send-reminder'));
        expect(sent, 1);
        expect(find.text(words), findsNothing);
      } else {
        expect(byKey('send-reminder'), findsNothing);
        await tap(tester, byKey('copy-reminder'));
        expect(copied, words);
        expect(sent, 0);
      }
    });
  }

  testWidgets('signing out from More goes back to sign in', (tester) async {
    await openApp(tester, estateApi());
    await tap(tester, byKey('tab-4'));
    await tap(tester, byKey('sign-out'));
    expect(byKey('sign-in'), findsOneWidget);
  });

  testWidgets('small phones and large text fit', (tester) async {
    tester.platformDispatcher.textScaleFactorTestValue = 1.5;
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await openApp(tester, estateApi(), size: const Size(340, 640));
    for (final page in ['tab-1', 'tab-2', 'tab-3', 'tab-4', 'more-subscribers', 'tab-4', 'more-allocations', 'tab-4', 'more-realtors', 'tab-4', 'more-overdue', 'remind-al-1']) {
      await tap(tester, byKey(page));
      // A second tap on a tab goes back to its first page.
      if (page == 'tab-4') await tap(tester, byKey(page));
    }
    await tester.tapAt(const Offset(10, 10));
    await tester.pumpAndSettle();
    await tap(tester, byKey('tab-3'));
    await tap(tester, byKey('record'));
    expect(tester.takeException(), isNull);
  });
}
