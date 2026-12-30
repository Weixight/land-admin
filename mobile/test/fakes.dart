import 'dart:convert';

import 'package:clock/clock.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:land_admin/api/models.dart';
import 'package:land_admin/main.dart';
import 'package:land_admin/state/session.dart';
import 'package:land_admin/survey/gnss_fix.dart';
import 'package:land_admin/survey/phone_gps.dart';
import 'package:land_admin/widgets/photo.dart';
import 'package:material_ui/material_ui.dart';

/// The company, as the server names it to someone with [roles].
Map<String, Object> workspace(List<String> roles) => {
      'company': {'name': 'Greenfield Estate', 'legalName': 'Greenfield Estate Ltd'},
      'roles': roles,
    };

Map<String, dynamic> authJson({String access = 'access-1', String refresh = 'refresh-1', bool phoneConfirmed = true}) => {
      'accessToken': access,
      'accessTokenExpiresAt': '2030-01-01T00:00:00Z',
      'refreshToken': refresh,
      'user': {
        'id': '00000000-0000-0000-0000-00000000000a',
        'fullName': 'Adebayo Ogunleye',
        'email': 'ade@example.com',
        'phoneNumber': '+2348031234567',
        'phoneConfirmed': phoneConfirmed,
        'kycStatus': 'NotStarted',
      },
    };

/// A small fake of the API: routes by method and path, and records every request.
class FakeApi {
  final requests = <http.Request>[];
  final routes = <String, http.Response Function(http.Request)>{};

  void on(String method, String path, http.Response Function(http.Request) handler) => routes['$method $path'] = handler;

  MockClient get client => MockClient((request) async {
        requests.add(request);
        final handler = routes['${request.method} ${request.url.path}'];
        return handler?.call(request) ?? http.Response('{"title":"Not found"}', 404);
      });

  static http.Response json(Object body, [int status = 200]) =>
      http.Response(jsonEncode(body), status, headers: {'content-type': 'application/json'});
}


// An estate with one plot sold and one free, side by side, as the server describes them.
Map<String, Object?> land(String id, String reference, {String? parent, String label = '', String name = '', double? size, String? availability, String? allocation, String? subscriber, String? standing, int plots = 0}) => {
      'id': id, 'parentId': parent, 'kind': parent == null ? 'WholeLand' : 'Allotment', 'reference': reference, 'name': name, 'plotSizeName': '60 × 120 ft', 'plotSquareMetres': 668.901888,
      'allottedSize': parent == null ? null : {'quantity': 1, 'unit': 'Plot'}, 'allottedSquareMetres': parent == null ? null : size, 'surveyedSquareMetres': null, 'signedSurveyId': null,
      'allotmentCount': plots, 'use': parent == null ? null : 'Residential', 'block': null, 'statedSquareMetres': null, 'planSquareMetres': parent == null ? size : null, 'adoptedPlanId': null,
      'availability': availability, 'allocationId': allocation, 'subscriberName': subscriber, 'standing': standing, 'label': label.isEmpty ? reference : label,
    };

final palmCourt = land('land-1', 'PC', name: 'Palm Court', size: 375900.8, plots: 2);
final sold = land('plot-1', 'PC-A-001', parent: 'land-1', label: 'A1', size: 668.901888, availability: 'Reserved', allocation: 'al-1', subscriber: 'Bello Sample', standing: 'Paying');
final free = land('plot-2', 'PC-A-002', parent: 'land-1', label: 'A2', size: 668.901888, availability: 'Available');

List<Map<String, double>> box(double east, double north, double width, double height) =>
    [for (final (e, n) in [(0.0, 0.0), (0.0, height), (width, height), (width, 0.0)]) {'east': east + e, 'north': north + n}];

final allocation = {
  'id': 'al-1', 'fileNumber': null, 'status': 'Reserved', 'subscriberId': 'su-1', 'subscriberName': 'Bello Sample', 'subscriberPhone': '+2348000000002',
  'parcels': [{'landId': 'plot-1', 'reference': 'PC-A-001', 'label': 'A1', 'use': 'Residential', 'squareMetres': 668.901888, 'price': 3000000, 'estateId': 'land-1', 'estateName': 'Palm Court', 'estateReference': 'PC'}],
  'price': 3000000, 'paid': 1800000, 'balance': 1200000, 'agreedOn': '2026-10-01', 'firstPayment': 1000000, 'months': 10, 'monthlyPayment': 200000,
  'standing': 'Paying', 'overdue': 0, 'nextDueOn': '2027-01-01', 'nextDueAmount': 200000,
};

final payment = {
  'id': 'pay-1', 'allocationId': 'al-1', 'subscriberName': 'Bello Sample', 'landReferences': ['PC-A-001'], 'amount': 200000, 'paidOn': '2026-12-23', 'method': 'BankTransfer',
  'reference': 'TRF-778', 'payer': {'name': 'Sade Sample', 'phone': null, 'relationship': 'Spouse', 'bank': 'First Bank'}, 'hasEvidence': false, 'voidedAt': null, 'voidReason': null,
};

/// The estate above, signed in to with [roles].
FakeApi estateApi({List<String> roles = const ['EstateManager']}) => FakeApi()
  ..on('POST', '/api/auth/login', (_) => FakeApi.json(authJson()))
  ..on('GET', '/api/me/workspace', (_) => FakeApi.json(workspace(roles)))
  ..on('GET', '/api/land', (_) => FakeApi.json([palmCourt]))
  ..on('GET', '/api/land/land-1', (_) => FakeApi.json(landDetail(palmCourt, [sold, free])))
  ..on('GET', '/api/land/plot-1', (_) => FakeApi.json(landDetail(sold)))
  ..on('GET', '/api/land/plot-2', (_) => FakeApi.json(landDetail(free)))
  ..on('GET', '/api/land/land-1/map', (_) => FakeApi.json({
        'boundary': box(0, 0, 40, 40), 'unplaced': 0,
        'parcels': [{'landId': 'plot-1', 'label': 'A1', 'corners': box(0, 0, 20, 40)}, {'landId': 'plot-2', 'label': 'A2', 'corners': box(20, 0, 20, 40)}],
      }))
  ..on('GET', '/api/sales/summary', (_) => FakeApi.json({'paid': 1800000, 'balance': 1200000, 'overdue': 0}))
  ..on('GET', '/api/allocations', (_) => FakeApi.json([allocation]))
  ..on('GET', '/api/allocations/al-1', (_) => FakeApi.json({'allocation': allocation, 'payments': [payment]}))
  ..on('GET', '/api/payments', (_) => FakeApi.json([payment]))
  ..on('GET', '/api/work', (_) => FakeApi.json(waiting(ready: roles.contains('SurveyOfficer') ? 0 : 1)))
  ..on('GET', '/api/sales/report', (_) => FakeApi.json({'months': [{'month': '2026-11-01', 'payments': 1, 'amount': 5}, {'month': '2026-12-01', 'payments': 2, 'amount': 2900000}]}))
  ..on('GET', '/api/sales/overdue', (_) => FakeApi.json([{'allocation': {...allocation, 'standing': 'Overdue', 'overdue': 400000}, 'daysLate': 33, 'remindedAt': null}]))
  ..on('GET', '/api/survey-records', (_) => FakeApi.json([]))
  ..on('GET', '/api/subscribers', (_) => FakeApi.json([]))
  ..on('GET', '/api/realtors', (_) => FakeApi.json([realtor]))
  ..on('GET', '/api/commissions/terms', (_) => FakeApi.json({'rate': 10, 'timing': 'AsPaid'}))
  ..on('GET', '/api/realtors/re-1', (_) => FakeApi.json({
        'realtor': realtor,
        'sales': [{'allocation': allocation, 'commission': {'rate': 7.5, 'earned': 135000, 'paid': 100000, 'owed': 35000}}],
        'payouts': [{'id': 'po-1', 'amount': 100000, 'paidOn': '2026-12-01', 'method': 'BankTransfer', 'reference': 'COM-1', 'voidedAt': null}],
      }));

final realtor = {
  'id': 're-1', 'name': 'Gbenga Sample', 'phone': '+2348000000021', 'bank': 'Sample Bank', 'accountNumber': '0000000021', 'accountName': null, 'rate': 7.5, 'isActive': true,
  'sales': 1, 'earned': 135000, 'paid': 100000, 'owed': 35000, 'overpaid': 0,
};

Map<String, Object?> waiting({int ready = 0}) => {
      'readyToAllot': ready, 'readyNames': [if (ready > 0) 'Ngozi Sample'], 'surveysToSign': 1, 'surveyLands': ['PC-A-002'],
      'overdue': ready, 'mostOverdueName': ready > 0 ? 'Bello Sample' : null, 'mostOverdueAmount': 400000 * ready, 'plansToFinish': [],
    };

Map<String, dynamic> landDetail(Map<String, Object?> land, [List<Object> plots = const []]) =>
    {'land': land, 'allotments': plots, 'surveys': [], 'allottedSquareMetres': 668.901888 * plots.length, 'remainingSquareMetres': null};

/// Opens the app already signed in.
Future<MemorySessionStorage> openApp(WidgetTester tester, FakeApi api, {PhoneGps gps = const PhoneGps(), PhotoPicker photos = const PhotoPicker(), Size size = const Size(600, 3000)}) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final storage = MemorySessionStorage(), session = Session(MemorySessionStorage());
  await session.signIn(AuthResponse.fromJson(authJson()));
  await tester.pumpWidget(LandAdminApp(session: session, storage: storage, httpClient: api.client, phoneGps: gps, photos: photos));
  await tester.pumpAndSettle();
  return storage;
}

Future<void> tap(WidgetTester tester, Finder what) async {
  await tester.ensureVisible(what);
  await tester.pumpAndSettle();
  await tester.tap(what);
  await tester.pumpAndSettle();
}

Finder byKey(String key) => find.byKey(Key(key));

class FakePhoneGps extends PhoneGps {
  const FakePhoneGps(this.latitude);
  final double Function() latitude;
  @override
  Stream<GnssFix> fixes() => Stream.periodic(const Duration(seconds: 1),
      (_) => GnssFix(latitude: latitude(), longitude: 3.9, quality: FixQuality.autonomous, horizontalAccuracy: 4, receivedAt: clock.now()));
}
