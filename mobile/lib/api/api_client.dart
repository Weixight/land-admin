import 'dart:convert';

import 'package:http/http.dart' as http;

import '../config.dart';
import '../state/session.dart';
import 'models.dart';

/// An API call failed. [message] is written for the person using the app.
class ApiException implements Exception {
  ApiException(this.status, this.message, [this.errors = const {}]);

  final int status;
  final String message;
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
    if (response.body.isEmpty) return null;
    return jsonDecode(response.body);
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
    await _session.signIn(AuthResponse.fromJson(jsonDecode(response.body) as Map<String, dynamic>));
    return true;
  }

  static ApiException _toException(http.Response r) {
    try {
      final j = jsonDecode(r.body) as Map<String, dynamic>;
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
