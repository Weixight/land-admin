import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:universal_ble/universal_ble.dart';

import 'receiver_link.dart';

class FoundReceiver {
  const FoundReceiver(this.id, this.name, {required this.isLowEnergy});
  final String id;
  final String name;
  final bool isLowEnergy;
}

/// Finds and opens Bluetooth receivers.
///
/// Most survey receivers speak classic Bluetooth serial, which Android supports and iPhones do not. Newer ones
/// also speak Bluetooth Low Energy, which works on both.
class BluetoothReceivers {
  const BluetoothReceivers();

  static const _methods = MethodChannel('land_admin/bluetooth_serial');
  static const _events = EventChannel('land_admin/bluetooth_serial/data');

  static bool get hasClassic => defaultTargetPlatform == TargetPlatform.android;

  Future<void> _prepare() async {
    try {
      await UniversalBle.requestPermissions();
    } on Exception {
      throw const LinkException('Allow Bluetooth for this app in the phone\'s settings.');
    }
    if (await UniversalBle.getBluetoothAvailabilityState() != AvailabilityState.poweredOn) {
      throw const LinkException('Turn on Bluetooth and try again.');
    }
  }

  /// Receivers already paired in Android's Bluetooth settings.
  Future<List<FoundReceiver>> paired() async {
    if (!hasClassic) return const [];
    await _prepare();
    try {
      final list = await _methods.invokeListMethod<Map<Object?, Object?>>('pairedDevices') ?? const [];
      return [for (final d in list) FoundReceiver(d['address']! as String, d['name']! as String, isLowEnergy: false)];
    } on PlatformException catch (e) {
      throw LinkException(e.message ?? 'Could not read the paired devices.');
    }
  }

  /// Named Low Energy devices nearby, as they are found. Cancel the subscription to stop looking.
  Stream<FoundReceiver> nearby() {
    late final StreamController<FoundReceiver> out;
    StreamSubscription<BleDevice>? scan;
    final seen = <String>{};
    out = StreamController(onListen: () async {
      try {
        await _prepare();
        if (!out.hasListener) return;
        scan = UniversalBle.scanStream.listen((d) {
          final name = d.name?.trim() ?? '';
          if (name.isNotEmpty && seen.add(d.deviceId)) out.add(FoundReceiver(d.deviceId, name, isLowEnergy: true));
        });
        await UniversalBle.startScan();
        // Cancelled while the scan was starting.
        if (!out.hasListener) await UniversalBle.stopScan();
      } on LinkException catch (e) {
        out.addError(e);
      } on Exception {
        out.addError(const LinkException('Could not look for Bluetooth receivers.'));
      }
    }, onCancel: () async {
      await scan?.cancel();
      if (scan != null) await UniversalBle.stopScan();
    });
    return out.stream;
  }

  Future<ReceiverLink> connect(FoundReceiver r) => r.isLowEnergy ? _LowEnergyLink.connect(r) : _connectClassic(r);

  Future<ReceiverLink> _connectClassic(FoundReceiver r) async {
    try {
      await _methods.invokeMethod<void>('connect', r.id);
      return _ClassicLink(r.name);
    } on PlatformException catch (e) {
      throw LinkException(e.message ?? 'Could not connect to ${r.name}.');
    }
  }
}

/// Classic Bluetooth serial, through MainActivity.kt.
class _ClassicLink implements ReceiverLink {
  _ClassicLink(this.name);

  @override
  final String name;
  @override
  late final Stream<Uint8List> bytes = BluetoothReceivers._events.receiveBroadcastStream().cast<Uint8List>();
  @override
  Future<void> write(Uint8List data) => BluetoothReceivers._methods.invokeMethod<void>('write', data);
  @override
  Future<void> close() => BluetoothReceivers._methods.invokeMethod<void>('disconnect');
}

/// The serial-port services that Low Energy modules in receivers offer: (service, sends to phone, takes from phone).
const _serialServices = [
  // Nordic UART
  ('6e400001-b5a3-f393-e0a9-e50e24dcca9e', '6e400003-b5a3-f393-e0a9-e50e24dcca9e', '6e400002-b5a3-f393-e0a9-e50e24dcca9e'),
  // Microchip transparent UART
  ('49535343-fe7d-4ae5-8fa9-9fafd205e455', '49535343-1e4d-4bd9-ba61-23c647249616', '49535343-8841-43f4-a8d4-ecbe34729bb3'),
  // HM-10 and compatibles use one characteristic both ways
  ('0000ffe0-0000-1000-8000-00805f9b34fb', '0000ffe1-0000-1000-8000-00805f9b34fb', '0000ffe1-0000-1000-8000-00805f9b34fb'),
];

class _LowEnergyLink implements ReceiverLink {
  _LowEnergyLink._(this._id, this.name, this._service, this._rx, this._chunk, this._withoutResponse);

  static Future<ReceiverLink> connect(FoundReceiver r) async {
    try {
      await UniversalBle.connect(r.id, timeout: const Duration(seconds: 15));
      final services = await UniversalBle.discoverServices(r.id);
      for (final (service, tx, rx) in _serialServices) {
        final found = services.where((s) => s.uuid == service).firstOrNull;
        final takes = found?.characteristics.where((c) => c.uuid == rx).firstOrNull;
        if (found == null || takes == null || !found.characteristics.any((c) => c.uuid == tx)) continue;

        var mtu = 23;
        try {
          mtu = await UniversalBle.requestMtu(r.id, 247);
        } on Exception {
          // Stay with the smallest size every device supports.
        }
        final link = _LowEnergyLink._(
            r.id, r.name, service, rx, (mtu - 3).clamp(20, 244), takes.properties.contains(CharacteristicProperty.writeWithoutResponse));
        link._listen(tx);
        await UniversalBle.subscribeNotifications(r.id, service, tx);
        return link;
      }
    } on Exception {
      await _quietly(() => UniversalBle.disconnect(r.id));
      throw LinkException('Could not connect to ${r.name}. Keep it close and try again.');
    }
    await _quietly(() => UniversalBle.disconnect(r.id));
    throw LinkException('${r.name} does not offer a data connection this app can use. Try classic Bluetooth or Wi-Fi.');
  }

  static Future<void> _quietly(Future<void> Function() f) async {
    try {
      await f();
    } on Exception {
      // Already gone.
    }
  }

  final String _id, _service, _rx;
  final int _chunk;
  final bool _withoutResponse;
  final _out = StreamController<Uint8List>();
  final _subscriptions = <StreamSubscription<Object?>>[];

  void _listen(String tx) {
    _subscriptions
      ..add(UniversalBle.characteristicValueStream(_id, tx).listen(_out.add))
      ..add(UniversalBle.connectionStream(_id).listen((connected) {
        if (!connected) _end();
      }));
  }

  void _end() {
    for (final s in _subscriptions) {
      s.cancel();
    }
    if (!_out.isClosed) _out.close();
  }

  @override
  final String name;
  @override
  Stream<Uint8List> get bytes => _out.stream;

  @override
  Future<void> write(Uint8List data) async {
    for (var i = 0; i < data.length; i += _chunk) {
      final end = i + _chunk < data.length ? i + _chunk : data.length;
      await UniversalBle.write(_id, _service, _rx, Uint8List.sublistView(data, i, end), withoutResponse: _withoutResponse);
    }
  }

  @override
  Future<void> close() async {
    _end();
    await _quietly(() => UniversalBle.disconnect(_id));
  }
}
