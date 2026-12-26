import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import '../api/models.dart';

/// Where the session is kept between launches. Secure storage on phones; a fake in tests.
abstract class SessionStorage {
  Future<String?> read(String key);
  Future<void> write(String key, String value);
  Future<void> delete(String key);
}

class SecureSessionStorage implements SessionStorage {
  const SecureSessionStorage();
  static const _storage = FlutterSecureStorage();

  @override
  Future<String?> read(String key) => _storage.read(key: key);
  @override
  Future<void> write(String key, String value) => _storage.write(key: key, value: value);
  @override
  Future<void> delete(String key) => _storage.delete(key: key);
}

class MemorySessionStorage implements SessionStorage {
  final values = <String, String>{};
  @override
  Future<String?> read(String key) async => values[key];
  @override
  Future<void> write(String key, String value) async => values[key] = value;
  @override
  Future<void> delete(String key) async => values.remove(key);
}

/// Who is signed in, and which estate they are working in.
class Session extends ChangeNotifier {
  Session(this._storage);

  static const _authKey = 'auth';
  static const _workspaceKey = 'workspace';

  final SessionStorage _storage;
  AuthResponse? _auth;
  Workspace? _workspace;

  AuthResponse? get auth => _auth;
  Workspace? get workspace => _workspace;

  /// The estates this person works for, as last seen.
  List<Workspace> estates = const [];
  bool get isSignedIn => _auth != null;

  /// Reopens the app signed in if this device still holds a session.
  Future<void> restore() async {
    try {
      final auth = await _storage.read(_authKey);
      if (auth != null) _auth = AuthResponse.fromJson(jsonDecode(auth) as Map<String, dynamic>);
      final ws = await _storage.read(_workspaceKey);
      if (ws != null) _workspace = Workspace.fromJson(jsonDecode(ws) as Map<String, dynamic>);
    } on Exception {
      // Storage can be wiped by the OS; start signed out.
      _auth = null;
      _workspace = null;
    }
    notifyListeners();
  }

  Future<void> signIn(AuthResponse auth) async {
    _auth = auth;
    await _storage.write(_authKey, jsonEncode(auth.toJson()));
    notifyListeners();
  }

  Future<void> updateUser(UserProfile user) async {
    if (_auth == null) return;
    await signIn(_auth!.withUser(user));
  }

  /// Stays in the current estate if the person still works there, with the roles they have now.
  Future<void> useEstates(List<Workspace> found) async {
    estates = found;
    await selectWorkspace(found.where((w) => w.tenant.slug == _workspace?.tenant.slug).firstOrNull ?? found.firstOrNull);
  }

  Future<void> selectWorkspace(Workspace? workspace) async {
    _workspace = workspace;
    if (workspace == null) {
      await _storage.delete(_workspaceKey);
    } else {
      await _storage.write(_workspaceKey, jsonEncode(workspace.toJson()));
    }
    notifyListeners();
  }

  Future<void> signOut() async {
    _auth = null;
    _workspace = null;
    estates = const [];
    await _storage.delete(_authKey);
    await _storage.delete(_workspaceKey);
    notifyListeners();
  }
}
