import 'dart:convert';

import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

const oyo = {
  'id': '00000000-0000-0000-0000-000000000001',
  'slug': 'oyo',
  'name': 'Oyo State Ministry of Lands',
  'kind': 'StateMinistry',
  'branding': {
    'appName': 'OYO LAND',
    'governmentName': 'OYO STATE GOVERNMENT',
    'agencyName': 'Oyo State Land Administration',
    'seal': 'OY',
    'tagline': 'Official mobile access to Oyo State land services.',
    'primaryColor': '#0B6B3A',
  },
  'parentStateSlug': null,
};

const greenfield = {
  'id': '00000000-0000-0000-0000-000000000002',
  'slug': 'greenfield-estate',
  'name': 'Greenfield Estate',
  'kind': 'PrivateEstate',
  'branding': {
    'appName': 'GREENFIELD',
    'governmentName': null,
    'agencyName': 'Greenfield Estate Ltd',
    'seal': 'GE',
    'tagline': 'Buy and pay for your plot with a verified allocation letter.',
    'primaryColor': '#1F5F8B',
  },
  'parentStateSlug': 'oyo',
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
        'isPlatformAdmin': false,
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
