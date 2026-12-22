import 'dart:convert';

import '../state/session.dart';
import 'survey_draft.dart';

/// Keeps unsent surveys, and the last land records seen, on the phone, because land often has no network.
/// Everything is held per person and per ministry or estate.
class FieldStore {
  FieldStore(this._storage, this._session);

  final SessionStorage _storage;
  final Session _session;

  String _key(String what) => 'field.${_session.auth?.user.id}.${_session.workspace?.tenant.slug}.$what';

  Future<SurveyDraft?> draft(String landId) async {
    try {
      final saved = await _storage.read(_key('draft.$landId'));
      return saved == null ? null : SurveyDraft.fromJson(jsonDecode(saved) as Map<String, dynamic>);
    } on FormatException {
      return null;
    }
  }

  Future<void> saveDraft(String landId, SurveyDraft draft) => _storage.write(_key('draft.$landId'), jsonEncode(draft.toJson()));
  Future<void> deleteDraft(String landId) => _storage.delete(_key('draft.$landId'));

  Future<Object?> cached(String what) async {
    try {
      final saved = await _storage.read(_key('cache.$what'));
      return saved == null ? null : jsonDecode(saved);
    } on FormatException {
      return null;
    }
  }

  Future<void> cache(String what, Object json) => _storage.write(_key('cache.$what'), jsonEncode(json));
}
