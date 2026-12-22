import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

/// Where RTK corrections come from: a caster run by a CORS network, or the surveyor's own base station.
class NtripSettings {
  const NtripSettings({required this.host, this.port = 2101, required this.mountPoint, this.user = '', this.password = ''});

  final String host;
  final int port;
  final String mountPoint;
  final String user;
  final String password;

  /// Kept on the survey, so the reference station can be traced later. Never includes the password.
  String get source => '$host:$port/$mountPoint';

  factory NtripSettings.fromJson(Map<String, dynamic> j) => NtripSettings(
      host: j['host'] as String, port: j['port'] as int, mountPoint: j['mountPoint'] as String, user: j['user'] as String, password: j['password'] as String);

  Map<String, dynamic> toJson() => {'host': host, 'port': port, 'mountPoint': mountPoint, 'user': user, 'password': password};
}

enum NtripState { off, connecting, streaming, retrying, refused }

/// Fetches corrections over the internet (NTRIP version 1) and hands them on for the receiver.
///
/// Lost connections are retried. A refusal, such as a wrong password, is not: casters block repeat offenders.
class NtripClient {
  NtripClient(this.settings, {required this.onCorrections, required this.onState, required this.latestGga, this.retryAfter = const Duration(seconds: 5)});

  static const ggaEvery = Duration(seconds: 10);
  static const silenceLimit = Duration(seconds: 20);
  static const _maxHeader = 4096;

  final NtripSettings settings;
  final void Function(Uint8List) onCorrections;
  final void Function(NtripState state, String? message) onState;

  /// Network casters need the receiver's rough position to pick or model a base station.
  final String? Function() latestGga;
  final Duration retryAfter;

  Socket? _socket;
  Timer? _retry, _gga, _silence;
  bool _closed = false;

  void start() => _connect();

  Future<void> stop() async {
    _closed = true;
    _drop();
    onState(NtripState.off, null);
  }

  void _drop() {
    _retry?.cancel();
    _gga?.cancel();
    _silence?.cancel();
    _socket?.destroy();
    _socket = null;
  }

  Future<void> _connect() async {
    onState(NtripState.connecting, null);
    final Socket socket;
    try {
      socket = await Socket.connect(settings.host, settings.port, timeout: const Duration(seconds: 10));
    } on SocketException {
      return _lost('Can\'t reach ${settings.host}. Check mobile data.');
    }
    if (_closed) return socket.destroy();
    _socket = socket;

    // A broken connection is reported through the stream below.
    unawaited(socket.done.catchError((_) {}));
    final login = base64Encode(utf8.encode('${settings.user}:${settings.password}'));
    socket.write('GET /${settings.mountPoint} HTTP/1.0\r\n'
        'Host: ${settings.host}\r\n'
        'User-Agent: NTRIP LandAdmin/1.0\r\n'
        '${settings.user.isEmpty ? '' : 'Authorization: Basic $login\r\n'}'
        '\r\n');

    final header = BytesBuilder();
    var streaming = false;
    _expectData();
    socket.listen((data) {
      if (_socket != socket) return;
      _expectData();
      if (streaming) return onCorrections(data);
      header.add(data);
      final rest = _readHeader(header.toBytes());
      if (rest == null) return; // More to come, or refused.
      streaming = true;
      onState(NtripState.streaming, null);
      _sendGga();
      _gga = Timer.periodic(ggaEvery, (_) => _sendGga());
      if (rest.isNotEmpty) onCorrections(rest);
    }, onError: (_) {
      if (_socket == socket) _lost('The connection to the correction service was lost.');
    }, onDone: () {
      if (_socket == socket) _lost('The correction service closed the connection.');
    });
  }

  /// Returns the bytes after the caster's reply once it has accepted, or null.
  Uint8List? _readHeader(Uint8List bytes) {
    final text = latin1.decode(bytes);
    final lineEnd = text.indexOf('\r\n');
    if (lineEnd < 0) {
      if (bytes.length > _maxHeader) _refuse('That address is not a correction service.');
      return null;
    }
    final status = text.substring(0, lineEnd);
    // Version 1 casters answer with this one line, then start the data.
    if (status.startsWith('ICY 200')) return Uint8List.sublistView(bytes, text.startsWith('\r\n', lineEnd + 2) ? lineEnd + 4 : lineEnd + 2);
    if (status.startsWith('SOURCETABLE')) {
      _refuse('There is no mount point called ${settings.mountPoint}.');
    } else if (status.contains('401') || status.contains('403') || status.toLowerCase().contains('bad password')) {
      _refuse('The correction service refused the user name or password.');
    } else if (RegExp(r'^HTTP/1\.\d 200').hasMatch(status)) {
      final end = text.indexOf('\r\n\r\n');
      if (end < 0) {
        if (bytes.length > _maxHeader) _refuse('That address is not a correction service.');
        return null;
      }
      final headers = text.substring(0, end).toLowerCase();
      if (headers.contains('sourcetable')) {
        _refuse('There is no mount point called ${settings.mountPoint}.');
      } else if (headers.contains('text/html') || headers.contains('chunked')) {
        _refuse('That address did not answer as a correction service.');
      } else {
        return Uint8List.sublistView(bytes, end + 4);
      }
    } else {
      _refuse('The correction service answered: $status');
    }
    return null;
  }

  void _sendGga() {
    if (latestGga() case final gga?) _socket?.write('$gga\r\n');
  }

  void _expectData() {
    _silence?.cancel();
    _silence = Timer(silenceLimit, () => _lost('No corrections are arriving.'));
  }

  void _lost(String message) {
    if (_closed) return;
    _drop();
    onState(NtripState.retrying, message);
    _retry = Timer(retryAfter, _connect);
  }

  void _refuse(String message) {
    _closed = true;
    _drop();
    onState(NtripState.refused, message);
  }
}
