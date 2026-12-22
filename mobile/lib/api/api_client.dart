import 'dart:convert';

import 'package:http/http.dart' as http;

import '../config.dart';
import '../state/session.dart';
import '../survey/area_units.dart';
import '../survey/survey_draft.dart';
import 'land_models.dart';
import 'models.dart';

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

  static const tenantHeader = 'X-Tenant';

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

  // Tenants and workspaces
  Future<List<Tenant>> tenants() async =>
      ((await _send('GET', 'api/tenants', authenticated: false)) as List).map((j) => Tenant.fromJson(j as Map<String, dynamic>)).toList();

  Future<List<Workspace>> workspaces() async =>
      ((await _send('GET', 'api/me/workspaces')) as List).map((j) => Workspace.fromJson(j as Map<String, dynamic>)).toList();

  Future<void> join(String tenantSlug, String role) => _send('POST', 'api/tenant/join', body: {'role': role}, tenant: tenantSlug);

  // Administration of the current workspace
  Future<List<Member>> members() async =>
      ((await _send('GET', 'api/tenant/members', tenant: _requireTenant())) as List).map((j) => Member.fromJson(j as Map<String, dynamic>)).toList();

  Future<void> grantRole(String email, String role) =>
      _send('POST', 'api/tenant/members', body: {'email': email, 'role': role}, tenant: _requireTenant());

  Future<void> revokeRole(String userId, String role) =>
      _send('DELETE', 'api/tenant/members/$userId/roles/${Uri.encodeComponent(role)}', tenant: _requireTenant());

  // Land and surveys in the current workspace. The raw JSON is returned where the phone keeps a copy for offline use.
  Future<List<dynamic>> landJson() async => await _send('GET', 'api/tenant/land', tenant: _requireTenant()) as List;

  Future<Map<String, dynamic>> landDetailJson(String id) async =>
      await _send('GET', 'api/tenant/land/$id', tenant: _requireTenant()) as Map<String, dynamic>;

  Future<Land> addLand(String reference, String name) async => Land.fromJson(
      await _send('POST', 'api/tenant/land', body: {'reference': reference, 'name': name}, tenant: _requireTenant()) as Map<String, dynamic>);

  Future<Land> allot(String landId, String reference, String name, double quantity, AreaUnit unit) async =>
      Land.fromJson(await _send('POST', 'api/tenant/land/$landId/allotments',
          body: {'reference': reference, 'name': name, 'size': {'quantity': quantity, 'unit': unit.apiName}}, tenant: _requireTenant()) as Map<String, dynamic>);

  Future<double> plotSize() async =>
      ((await _send('GET', 'api/tenant/survey-settings', tenant: _requireTenant()) as Map<String, dynamic>)['plotSquareMetres'] as num).toDouble();

  Future<void> setPlotSize(double squareMetres) =>
      _send('PUT', 'api/tenant/survey-settings', body: {'plotSquareMetres': squareMetres}, tenant: _requireTenant());

  Future<Survey> submitSurvey(String landId, SurveyDraft draft) async =>
      Survey.fromJson(await _send('POST', 'api/tenant/land/$landId/surveys', body: draft.toJson(), tenant: _requireTenant()) as Map<String, dynamic>);

  Future<Survey> survey(String id) async =>
      Survey.fromJson(await _send('GET', 'api/tenant/surveys/$id', tenant: _requireTenant()) as Map<String, dynamic>);

  Future<Survey> signSurvey(String id, {required String surveyorName, required String licence, required bool beaconsConfirmed}) async =>
      Survey.fromJson(await _send('POST', 'api/tenant/surveys/$id/sign',
          body: {'surveyorName': surveyorName, 'licence': licence, 'beaconsConfirmed': beaconsConfirmed}, tenant: _requireTenant()) as Map<String, dynamic>);

  Future<Survey> returnSurvey(String id, String remarks) async =>
      Survey.fromJson(await _send('POST', 'api/tenant/surveys/$id/return', body: {'remarks': remarks}, tenant: _requireTenant()) as Map<String, dynamic>);

  String _requireTenant() => _session.workspace?.tenant.slug ?? (throw StateError('Choose a workspace first.'));

  Future<dynamic> _send(String method, String path,
      {Object? body, bool authenticated = true, String? tenant, bool retried = false}) async {
    final request = http.Request(method, _base.resolve(path));
    request.headers['Accept'] = 'application/json';
    if (body != null) {
      request.headers['Content-Type'] = 'application/json';
      request.body = jsonEncode(body);
    }
    final auth = _session.auth;
    if (authenticated && auth != null) request.headers['Authorization'] = 'Bearer ${auth.accessToken}';
    if (tenant != null) request.headers[tenantHeader] = tenant;

    final http.Response response;
    try {
      response = await http.Response.fromStream(await _http.send(request));
    } on http.ClientException {
      throw ApiException(0, 'No connection to the land administration service. Check your internet and try again.');
    }

    if (response.statusCode == 401 && authenticated && !retried && await _tryRefresh()) {
      return _send(method, path, body: body, authenticated: authenticated, tenant: tenant, retried: true);
    }
    if (response.statusCode >= 400) throw _toException(response);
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
