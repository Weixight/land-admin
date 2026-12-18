import 'package:flutter/foundation.dart';

/// Where the API lives. Override at build time:
///   flutter run --dart-define=API_BASE_URL=https://api.example.org/
class AppConfig {
  static const _fromBuild = String.fromEnvironment('API_BASE_URL');

  static String get apiBaseUrl {
    if (_fromBuild.isNotEmpty) return _fromBuild.endsWith('/') ? _fromBuild : '$_fromBuild/';
    // The Android emulator reaches the developer's machine at 10.0.2.2.
    if (!kIsWeb && defaultTargetPlatform == TargetPlatform.android) return 'http://10.0.2.2:5129/';
    return 'http://localhost:5129/';
  }
}
