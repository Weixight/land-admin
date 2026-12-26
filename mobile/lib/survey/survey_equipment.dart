import 'dart:async';
import 'dart:convert';

import 'package:flutter/foundation.dart';

import '../state/session.dart';
import 'gnss_fix.dart';
import 'links/practice_link.dart';
import 'links/receiver_link.dart';
import 'nmea.dart';
import 'ntrip_client.dart';
import 'survey_draft.dart';

/// The connected survey receiver and its corrections. It stays connected as the surveyor moves between screens.
class SurveyEquipment extends ChangeNotifier {
  SurveyEquipment(this._storage);

  static const _ntripKey = 'survey.ntrip';
  static const _heightKey = 'survey.antennaHeight';

  /// A receiver that has said nothing for this long is not giving live positions.
  static const staleAfter = Duration(seconds: 4);

  final SessionStorage _storage;
  final _fixes = StreamController<GnssFix>.broadcast();

  ReceiverLink? _link;
  StreamSubscription<Uint8List>? _reading;
  NmeaReader _nmea = NmeaReader();
  Timer? _stale;
  NtripClient? _ntrip;

  // One write at a time, so corrections reach the receiver whole and in order.
  Future<void> _writing = Future.value();
  int _queued = 0;

  GnssFix? latest;
  String? lostMessage;
  NtripState corrections = NtripState.off;
  String? correctionsMessage;
  NtripSettings? ntrip;
  double antennaHeight = 2.0;

  Stream<GnssFix> get fixes => _fixes.stream;
  ReceiverLink? get link => _link;
  bool get isConnected => _link != null;

  /// Someone chose to go on with the phone's own GPS instead of a receiver.
  bool usesPhone = false;
  bool get isReady => isConnected || usesPhone;

  void usePhone() {
    usesPhone = true;
    notifyListeners();
  }

  bool get isPractice => _link is PracticeLink;
  SurveyMethod get method => isPractice ? SurveyMethod.practice : SurveyMethod.rtkReceiver;

  /// Without this app's own corrections, the receiver is getting them by itself: over radio or its own SIM.
  String? get correctionSource => isPractice
      ? null
      : corrections == NtripState.streaming
          ? ntrip?.source
          : (latest?.quality == FixQuality.rtkFixed ? 'Receiver\'s own radio or SIM' : null);

  Future<void> restore() async {
    try {
      if (await _storage.read(_ntripKey) case final saved?) ntrip = NtripSettings.fromJson(jsonDecode(saved) as Map<String, dynamic>);
      antennaHeight = double.tryParse(await _storage.read(_heightKey) ?? '') ?? antennaHeight;
    } on Exception {
      // Start with the defaults.
    }
    notifyListeners();
  }

  Future<void> setAntennaHeight(double metres) async {
    antennaHeight = metres;
    notifyListeners();
    await _storage.write(_heightKey, '$metres');
  }

  Future<void> use(ReceiverLink link) async {
    await disconnect();
    _link = link;
    usesPhone = false;
    _nmea = NmeaReader();
    lostMessage = null;
    _reading = link.bytes.listen((bytes) {
      for (final fix in _nmea.add(bytes)) {
        latest = fix;
        _stale?.cancel();
        _stale = Timer(staleAfter, () {
          latest = null;
          notifyListeners();
        });
        _fixes.add(fix);
        notifyListeners();
      }
    }, onError: (_) => _lost(link), onDone: () => _lost(link));
    notifyListeners();
  }

  void _lost(ReceiverLink link) {
    if (_link != link) return;
    unawaited(disconnect());
    lostMessage = 'The connection to ${link.name} was lost.';
    notifyListeners();
  }

  Future<void> disconnect() async {
    final link = _link;
    if (link == null) return;
    _link = null;
    latest = null;
    _stale?.cancel();
    notifyListeners();
    await stopCorrections();
    await _reading?.cancel();
    try {
      await link.close();
    } on Exception {
      // It is already gone.
    }
  }

  Future<void> startCorrections(NtripSettings settings) async {
    await stopCorrections();
    ntrip = settings;
    _ntrip = NtripClient(settings, latestGga: () => _nmea.lastGga, onCorrections: _forward, onState: (state, message) {
      corrections = state;
      correctionsMessage = message;
      notifyListeners();
    })
      ..start();
    await _storage.write(_ntripKey, jsonEncode(settings.toJson()));
  }

  Future<void> stopCorrections() async {
    final client = _ntrip;
    _ntrip = null;
    await client?.stop();
  }

  void _forward(Uint8List data) {
    final link = _link;
    // Late corrections are useless, so drop them if the link can't keep up.
    if (link == null || _queued > 20) return;
    _queued++;
    _writing = _writing.then((_) => link.write(data)).catchError((_) {}).whenComplete(() => _queued--);
  }

  @override
  void dispose() {
    unawaited(disconnect());
    _fixes.close();
    super.dispose();
  }
}
