import 'dart:convert';
import 'dart:typed_data';

import 'package:http/http.dart' as http;
import 'package:http_parser/http_parser.dart';

import '../config.dart';
import '../state/session.dart';
import '../survey/area_units.dart';
import '../survey/survey_draft.dart';
import 'land_models.dart';
import 'map_models.dart';
import 'models.dart';
import 'sales_models.dart';

/// An API call failed. [message] is written for the person using the app.
class ApiException implements Exception {
  ApiException(this.status, this.message, [this.errors = const {}]);

  final int status;
  final String message;

  /// The request never reached the service, which is common out on the land.
  bool get isOffline => status == 0;
  final Map<String, List<String>> errors;

  @override
  String toString() => message;
}

/// Typed client for the land administration API. Refreshes the access token once on a 401.
class ApiClient {
  ApiClient(this._session, {http.Client? httpClient, String? baseUrl})
      : _http = httpClient ?? http.Client(),
        _base = Uri.parse(baseUrl ?? AppConfig.apiBaseUrl);

  final Session _session;
  final http.Client _http;
  final Uri _base;

  // Auth
  Future<AuthResponse> login(String email, String password) async {
    final auth = AuthResponse.fromJson(await _send('POST', 'api/auth/login', body: {'email': email, 'password': password}, authenticated: false));
    await _session.signIn(auth);
    return auth;
  }

  Future<AuthResponse> register({required String fullName, required String email, required String phoneNumber, required String password}) async {
    final auth = AuthResponse.fromJson(await _send('POST', 'api/auth/register',
        body: {'fullName': fullName, 'email': email, 'phoneNumber': phoneNumber, 'password': password}, authenticated: false));
    await _session.signIn(auth);
    return auth;
  }

  Future<void> logout() async {
    final auth = _session.auth;
    if (auth != null) {
      try {
        await _send('POST', 'api/auth/logout', body: {'refreshToken': auth.refreshToken});
      } on Exception {
        // Signing out on this device is what matters.
      }
    }
    await _session.signOut();
  }

  Future<void> sendPhoneCode() => _send('POST', 'api/auth/phone/send-code');

  Future<UserProfile> verifyPhone(String code) async {
    final user = UserProfile.fromJson(await _send('POST', 'api/auth/phone/verify', body: {'code': code}));
    await _session.updateUser(user);
    return user;
  }

  /// The company's name, for the screens someone sees before they sign in. Null until it is set up on the web app.
  Future<String?> companyName() async => (await _send('GET', 'api/setup', authenticated: false) as Map<String, dynamic>)['companyName'] as String?;

  /// The company, and what this person does in it.
  Future<Workspace> workspace() async => Workspace.fromJson(await _call('GET', 'me/workspace') as Map<String, dynamic>);

  // The team
  Future<List<Member>> members() async =>
      ((await _send('GET', 'api/members')) as List).map((j) => Member.fromJson(j as Map<String, dynamic>)).toList();

  Future<void> grantRole(String email, String role) =>
      _send('POST', 'api/members', body: {'email': email, 'role': role});

  Future<void> revokeRole(String userId, String role) =>
      _send('DELETE', 'api/members/$userId/roles/${Uri.encodeComponent(role)}');

  // Land and surveys in the current workspace. The raw JSON is returned where the phone keeps a copy for offline use.
  Future<List<dynamic>> landJson() async => await _send('GET', 'api/land') as List;

  Future<Map<String, dynamic>> landDetailJson(String id) async =>
      await _send('GET', 'api/land/$id') as Map<String, dynamic>;

  Future<Land> addLand(String reference, String name) async => Land.fromJson(
      await _send('POST', 'api/land', body: {'reference': reference, 'name': name}) as Map<String, dynamic>);

  Future<Map<String, dynamic>> mapJson(String landId) async => await _call('GET', 'land/$landId/map') as Map<String, dynamic>;
  Future<Map<String, dynamic>> cornersJson(String landId) async => await _call('GET', 'land/$landId/corners') as Map<String, dynamic>;

  /// Shows an exact size cut from the open part of a land, without keeping it.
  Future<CutPreview> previewCut(String landId, double quantity, AreaUnit unit) async =>
      CutPreview.fromJson(await _call('POST', 'land/$landId/cut/preview', _cut(quantity, unit, null)) as Map<String, dynamic>);

  Future<Land> cut(String landId, double quantity, AreaUnit unit, String? usedFor) async =>
      Land.fromJson(await _call('POST', 'land/$landId/cut', _cut(quantity, unit, usedFor)) as Map<String, dynamic>);

  static Map<String, dynamic> _cut(double quantity, AreaUnit unit, String? usedFor) =>
      {'size': {'quantity': quantity, 'unit': unit.apiName}, 'use': 'Farmland', 'name': usedFor};

  Future<List<SurveyRecord>> surveyRecords() async => _all(await _call('GET', 'survey-records'), SurveyRecord.fromJson);

  // Paper plans
  /// Uploads a photo and returns the file's id.
  Future<String> upload(Uint8List bytes, String name) async {
    final type = name.toLowerCase().endsWith('.png') ? 'png' : 'jpeg';
    return (await _send('POST', 'api/files', file: (bytes: bytes, name: name, type: type)) as Map)['id'] as String;
  }

  Future<PaperPlan> importPlan(String landId, String fileId) async => PaperPlan.fromJson(await _call('POST', 'land/$landId/plans', {'fileId': fileId}) as Map<String, dynamic>);
  Future<PaperPlan> plan(String id) async => PaperPlan.fromJson(await _call('GET', 'plans/$id') as Map<String, dynamic>);
  Future<Uint8List> planFile(String id) async => await _send('GET', 'api/plans/$id/file', raw: true) as Uint8List;
  Future<PaperPlan> previewPlan(String id, Map<String, dynamic> boundary) async =>
      PaperPlan.fromJson(await _call('POST', 'plans/$id/boundary/preview', boundary) as Map<String, dynamic>);
  Future<PaperPlan> savePlan(String id, Map<String, dynamic> boundary) async => PaperPlan.fromJson(await _call('PUT', 'plans/$id/boundary', boundary) as Map<String, dynamic>);

  /// What is printed on the plan. [stated] is the area, to compare with the one worked out.
  Future<void> describePlan(PaperPlan plan, {required double? stated, required AreaUnit unit}) => _call('PUT', 'plans/${plan.id}/title', {
        'planNumber': plan.planNumber,
        'surveyorName': plan.surveyorName,
        'surveyedOn': plan.surveyedOn,
        'statedArea': stated == null ? null : {'quantity': stated, 'unit': unit.apiName},
      });

  Future<void> adoptPlan(String id) => _call('POST', 'plans/$id/adopt');

  // Subscribers, allocations and payments
  Future<SalesSummary> salesSummary(String landId) async => SalesSummary.fromJson(await _call('GET', 'sales/summary?landId=$landId') as Map<String, dynamic>);

  Future<List<Subscriber>> subscribers({String search = '', int take = 50}) async =>
      _all(await _call('GET', 'subscribers?take=$take&search=${Uri.encodeQueryComponent(search)}'), Subscriber.fromJson);

  Future<(Subscriber, List<Allocation>)> subscriber(String id) async {
    final j = await _call('GET', 'subscribers/$id') as Map<String, dynamic>;
    return (Subscriber.fromJson(j['subscriber'] as Map<String, dynamic>), _all(j['allocations'], Allocation.fromJson));
  }

  Future<Subscriber> addSubscriber({required String name, required String phone, required bool isCompany, String? kinName, String? kinPhone}) async =>
      Subscriber.fromJson(await _call('POST', 'subscribers',
          {'kind': isCompany ? 'Organisation' : 'Individual', 'name': name, 'phone': phone, 'nextOfKinName': kinName, 'nextOfKinPhone': kinPhone}) as Map<String, dynamic>);

  /// [status] is Reserved, Ready, Allotted or Cancelled. Ready ones are reserved and fully paid for.
  Future<List<Allocation>> allocations({String search = '', String? status, int take = 200}) async =>
      _all(await _call('GET', 'allocations?take=$take&search=${Uri.encodeQueryComponent(search)}${status == null ? '' : '&status=$status'}'), Allocation.fromJson);

  /// Money received since the first of this month, in Nigeria.
  Future<double> receivedThisMonth() async => ((((await _call('GET', 'sales/report') as Map)['months'] as List).last as Map)['amount'] as num).toDouble();

  Future<WorkWaiting> work() async => WorkWaiting.fromJson(await _call('GET', 'work') as Map<String, dynamic>);
  Future<List<LateAllocation>> overdue() async => _all(await _call('GET', 'sales/overdue'), LateAllocation.fromJson);
  Future<Reminder> reminder(String allocationId) async => Reminder.fromJson(await _call('GET', 'allocations/$allocationId/reminder') as Map<String, dynamic>);
  Future<void> sendReminder(String allocationId) => _call('POST', 'allocations/$allocationId/reminder');

  Future<(Allocation, List<Payment>)> allocation(String id) async {
    final j = await _call('GET', 'allocations/$id') as Map<String, dynamic>;
    return (Allocation.fromJson(j['allocation'] as Map<String, dynamic>), _all(j['payments'], Payment.fromJson));
  }

  /// Reserves land. With [months], the rest of the price is paid monthly after [firstPayment].
  /// [realtorId] is who brought the buyer. Without [commissionRate] they get their own rate, or the company's.
  Future<Allocation> allocate(
          {required String subscriberId, required String landId, required double price, int months = 0, double? firstPayment, String? realtorId, double? commissionRate}) async =>
      Allocation.fromJson(await _call('POST', 'allocations', {
        'subscriberId': subscriberId,
        'parcels': [{'landId': landId, 'price': price}],
        'months': months,
        'firstPayment': months == 0 ? null : firstPayment,
        'realtorId': ?realtorId,
        if (realtorId != null) 'commissionRate': commissionRate,
      }) as Map<String, dynamic>);

  /// Allots reserved land. [despiteBalance] is staff saying yes to land that isn't fully paid for.
  Future<void> confirmAllocation(String id, {required bool despiteBalance}) => _call('POST', 'allocations/$id/allot', {'despiteBalance': despiteBalance});

  // Realtors
  Future<List<Realtor>> realtors({String search = '', int take = 50}) async =>
      _all(await _call('GET', 'realtors?take=$take&search=${Uri.encodeQueryComponent(search)}'), Realtor.fromJson);
  Future<RealtorDetail> realtor(String id) async => RealtorDetail.fromJson(await _call('GET', 'realtors/$id') as Map<String, dynamic>);
  Future<Realtor> addRealtor({required String name, required String phone, String? bank, String? accountNumber, String? accountName}) async =>
      Realtor.fromJson(await _call('POST', 'realtors', {'name': name, 'phone': phone, 'bank': bank, 'accountNumber': accountNumber, 'accountName': accountName}) as Map<String, dynamic>);

  /// The commission a realtor gets when they have no rate of their own, in percent.
  Future<double> usualCommission() async => ((await _call('GET', 'commissions/terms') as Map)['rate'] as num).toDouble();

  Future<List<Payment>> payments({String search = '', int take = 50}) async =>
      _all(await _call('GET', 'payments?take=$take&search=${Uri.encodeQueryComponent(search)}'), Payment.fromJson);

  Future<Payment> recordPayment(String allocationId, Map<String, dynamic> payment) async =>
      Payment.fromJson(await _call('POST', 'allocations/$allocationId/payments', payment) as Map<String, dynamic>);

  /// The signed-in subscriber's own land, in every estate that has their confirmed number.
  /// Empty for someone whose number is not confirmed yet, or who is not a subscriber.
  Future<List<MyAllocation>> myLand() async {
    try {
      return _all((await _call('GET', 'my-land') as Map<String, dynamic>)['allocations'], MyAllocation.fromJson);
    } on ApiException catch (e) {
      if (e.status == 403 || e.status == 404) return const [];
      rethrow;
    }
  }

  // Surveys
  Future<Survey> submitSurvey(String landId, SurveyDraft draft) async =>
      Survey.fromJson(await _send('POST', 'api/land/$landId/surveys', body: draft.toJson()) as Map<String, dynamic>);

  Future<Survey> survey(String id) async =>
      Survey.fromJson(await _send('GET', 'api/surveys/$id') as Map<String, dynamic>);

  Future<Survey> signSurvey(String id, {required String surveyorName, required String licence, required bool beaconsConfirmed}) async =>
      Survey.fromJson(await _send('POST', 'api/surveys/$id/sign',
          body: {'surveyorName': surveyorName, 'licence': licence, 'beaconsConfirmed': beaconsConfirmed}) as Map<String, dynamic>);

  Future<Survey> returnSurvey(String id, String remarks) async =>
      Survey.fromJson(await _send('POST', 'api/surveys/$id/return', body: {'remarks': remarks}) as Map<String, dynamic>);

  static List<T> _all<T>(Object? json, T Function(Map<String, dynamic>) of) => [for (final j in json as List) of(j as Map<String, dynamic>)];

  Future<dynamic> _call(String method, String path, [Object? body]) => _send(method, 'api/$path', body: body);


  Future<dynamic> _send(String method, String path,
      {Object? body, ({Uint8List bytes, String name, String type})? file, bool authenticated = true, bool raw = false, bool retried = false}) async {
    final http.BaseRequest request;
    if (file != null) {
      request = http.MultipartRequest(method, _base.resolve(path))
        ..files.add(http.MultipartFile.fromBytes('file', file.bytes, filename: file.name, contentType: MediaType('image', file.type)));
    } else {
      final plain = request = http.Request(method, _base.resolve(path));
      if (body != null) {
        plain.headers['Content-Type'] = 'application/json';
        plain.body = jsonEncode(body);
      }
    }
    request.headers['Accept'] = 'application/json';
    final auth = _session.auth;
    if (authenticated && auth != null) request.headers['Authorization'] = 'Bearer ${auth.accessToken}';

    final http.Response response;
    try {
      response = await http.Response.fromStream(await _http.send(request));
    } on http.ClientException {
      throw ApiException(0, 'No connection to the estate\'s service. Check your internet and try again.');
    }

    if (response.statusCode == 401 && authenticated && !retried && await _tryRefresh()) {
      return _send(method, path, body: body, file: file, authenticated: authenticated, raw: raw, retried: true);
    }
    if (response.statusCode >= 400) throw _toException(response);
    if (raw) return response.bodyBytes;
    if (response.bodyBytes.isEmpty) return null;
    return _decode(response);
  }

  Future<bool> _tryRefresh() async {
    final auth = _session.auth;
    if (auth == null) return false;
    final response = await _http.post(_base.resolve('api/auth/refresh'),
        headers: {'Content-Type': 'application/json'}, body: jsonEncode({'refreshToken': auth.refreshToken}));
    if (response.statusCode != 200) {
      await _session.signOut();
      return false;
    }
    await _session.signIn(AuthResponse.fromJson(_decode(response) as Map<String, dynamic>));
    return true;
  }

  /// JSON is UTF-8. Error replies don't name a charset, and the http package would then guess Latin-1 and garble "m²".
  static dynamic _decode(http.Response r) => jsonDecode(utf8.decode(r.bodyBytes));

  static ApiException _toException(http.Response r) {
    try {
      final j = _decode(r) as Map<String, dynamic>;
      final errors = <String, List<String>>{
        for (final e in ((j['errors'] as Map<String, dynamic>?) ?? {}).entries) e.key: (e.value as List).cast<String>(),
      };
      final message = errors.values.expand((v) => v).firstOrNull ?? j['detail'] as String? ?? j['title'] as String?;
      if (message != null) return ApiException(r.statusCode, message, errors);
    } on FormatException {
      // Not a problem-details body.
    }
    return ApiException(r.statusCode, switch (r.statusCode) {
      401 => 'Your email or password is not right, or your session has ended.',
      403 => 'You do not have permission to do that here.',
      429 => 'Too many attempts. Wait a minute and try again.',
      _ => 'Something went wrong. Please try again.',
    });
  }
}
