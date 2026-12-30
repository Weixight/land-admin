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
    api.on('GET', '/api/me/workspace', (r) => r.headers['Authorization'] == 'Bearer new'
        ? FakeApi.json(workspace(['EstateManager']))
        : FakeApi.json({'title': 'Unauthorized'}, 401));
    api.on('POST', '/api/auth/refresh', (_) => FakeApi.json(authJson(access: 'new', refresh: 'r2')));

    final here = await client.workspace();

    expect(here.company, 'Greenfield Estate');
    expect(session.auth!.refreshToken, 'r2');
  });

  test('a failed refresh signs the person out', () async {
    await session.signIn(AuthResponse.fromJson(authJson()));
    api.on('GET', '/api/me/workspace', (_) => FakeApi.json({'title': 'Unauthorized'}, 401));
    api.on('POST', '/api/auth/refresh', (_) => FakeApi.json({'title': 'Unauthorized'}, 401));

    await expectLater(client.workspace(), throwsA(isA<ApiException>()));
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

  test('someone who is not a subscriber has no land, but a real failure is not hidden', () async {
    await session.signIn(AuthResponse.fromJson(authJson()));
    for (final status in [403, 404]) {
      api.on('GET', '/api/my-land', (_) => FakeApi.json({'title': 'No'}, status));
      expect(await client.myLand(), isEmpty);
    }
    api.on('GET', '/api/my-land', (_) => FakeApi.json({'title': 'Broken'}, 500));
    await expectLater(client.myLand(), throwsA(isA<ApiException>()));
  });

  test('a phone signed in before the app belonged to one company stays signed in', () async {
    final storage = MemorySessionStorage()
      ..values['auth'] = jsonEncode(authJson())
      ..values['workspace'] = '{"tenant":{"id":"1","slug":"greenfield-estate","name":"Greenfield Estate","kind":"PrivateEstate"},"roles":["EstateManager"]}';
    final old = Session(storage);
    await old.restore();
    expect((old.isSignedIn, old.workspace?.company), (true, 'Greenfield Estate'));
  });

  test('error messages keep symbols such as m² when the reply names no charset', () async {
    final session = Session(MemorySessionStorage());
    final api = FakeApi()
      ..on('GET', '/api/me/workspace', (_) => http.Response.bytes(utf8.encode('{"title":"Conflict","detail":"Only 40 m² is left."}'), 409,
          headers: {'content-type': 'application/problem+json'}));
    await expectLater(ApiClient(session, httpClient: api.client).workspace(),
        throwsA(isA<ApiException>().having((e) => e.message, 'message', 'Only 40 m² is left.')));
  });
}
