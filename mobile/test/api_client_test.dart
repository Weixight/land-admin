import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:land_admin/api/api_client.dart';
import 'package:land_admin/api/models.dart';
import 'package:land_admin/state/session.dart';

import 'fakes.dart';

void main() {
  late FakeApi api;
  late Session session;
  late ApiClient client;

  setUp(() async {
    api = FakeApi();
    session = Session(MemorySessionStorage());
    client = ApiClient(session, httpClient: api.client, baseUrl: 'http://api.test/');
  });

  test('a 401 refreshes the token once and retries the call', () async {
    await session.signIn(AuthResponse.fromJson(authJson(access: 'old', refresh: 'r1')));
    api.on('GET', '/api/me/workspaces', (r) => r.headers['Authorization'] == 'Bearer new'
        ? FakeApi.json([{'tenant': greenfield, 'roles': ['EstateManager']}])
        : FakeApi.json({'title': 'Unauthorized'}, 401));
    api.on('POST', '/api/auth/refresh', (_) => FakeApi.json(authJson(access: 'new', refresh: 'r2')));

    final workspaces = await client.workspaces();

    expect(workspaces.single.tenant.slug, 'greenfield-estate');
    expect(session.auth!.refreshToken, 'r2');
  });

  test('a failed refresh signs the person out', () async {
    await session.signIn(AuthResponse.fromJson(authJson()));
    api.on('GET', '/api/me/workspaces', (_) => FakeApi.json({'title': 'Unauthorized'}, 401));
    api.on('POST', '/api/auth/refresh', (_) => FakeApi.json({'title': 'Unauthorized'}, 401));

    await expectLater(client.workspaces(), throwsA(isA<ApiException>()));
    expect(session.isSignedIn, isFalse);
  });

  test('validation problems become a readable message', () async {
    api.on('POST', '/api/auth/register', (_) => FakeApi.json({
          'title': 'One or more validation errors occurred.',
          'errors': {'phoneNumber': ['Enter a valid phone number, for example 08031234567 or +2348031234567.']},
        }, 400));

    await expectLater(
      client.register(fullName: 'A B', email: 'a@b.c', phoneNumber: '1', password: 'Password1'),
      throwsA(isA<ApiException>().having((e) => e.message, 'message', startsWith('Enter a valid phone number'))),
    );
  });

  test('tenant calls carry the X-Tenant header of the chosen workspace', () async {
    await session.signIn(AuthResponse.fromJson(authJson()));
    await session.selectWorkspace(Workspace.fromJson({'tenant': greenfield, 'roles': ['Administrator']}));
    api.on('GET', '/api/tenant/members', (_) => FakeApi.json([]));

    await client.members();

    expect(api.requests.last.headers[ApiClient.tenantHeader], 'greenfield-estate');
  });

  test('error messages keep symbols such as m² when the reply names no charset', () async {
    final session = Session(MemorySessionStorage());
    final api = FakeApi()
      ..on('GET', '/api/me/workspaces', (_) => http.Response.bytes(utf8.encode('{"title":"Conflict","detail":"Only 40 m² is left."}'), 409,
          headers: {'content-type': 'application/problem+json'}));
    await expectLater(ApiClient(session, httpClient: api.client).workspaces(),
        throwsA(isA<ApiException>().having((e) => e.message, 'message', 'Only 40 m² is left.')));
  });
}
