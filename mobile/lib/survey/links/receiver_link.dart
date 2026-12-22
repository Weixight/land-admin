import 'dart:async';
import 'dart:io';
import 'dart:typed_data';

/// An open two-way connection to a survey receiver: positions come in, corrections go out.
abstract class ReceiverLink {
  String get name;

  /// Bytes from the receiver. The stream ends when the connection does.
  Stream<Uint8List> get bytes;

  Future<void> write(Uint8List data);
  Future<void> close();
}

/// Could not open a connection. [message] is written for the surveyor.
class LinkException implements Exception {
  const LinkException(this.message);
  final String message;
  @override
  String toString() => message;
}

/// A receiver on the same Wi-Fi network, or whose own hotspot the phone has joined.
class WifiLink implements ReceiverLink {
  WifiLink._(this._socket, this.name) {
    unawaited(_socket.done.catchError((_) {}));
  }

  static Future<WifiLink> connect(String host, int port) async {
    try {
      final socket = await Socket.connect(host, port, timeout: const Duration(seconds: 8));
      socket.setOption(SocketOption.tcpNoDelay, true);
      return WifiLink._(socket, 'Wi-Fi receiver $host');
    } on SocketException {
      throw LinkException('No receiver answered at $host, port $port. Check that the phone is on the receiver\'s Wi-Fi.');
    }
  }

  final Socket _socket;

  @override
  final String name;
  @override
  Stream<Uint8List> get bytes => _socket;
  @override
  Future<void> write(Uint8List data) async => _socket.add(data);
  @override
  Future<void> close() async => _socket.destroy();
}
