import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:land_admin/state/session.dart';
import 'package:land_admin/survey/geodesy.dart';
import 'package:land_admin/survey/links/practice_link.dart';
import 'package:land_admin/survey/links/receiver_link.dart';
import 'package:land_admin/survey/ntrip_client.dart';
import 'package:land_admin/survey/nmea.dart';
import 'package:land_admin/survey/point_averager.dart';
import 'package:land_admin/survey/survey_draft.dart';
import 'package:land_admin/survey/survey_equipment.dart';

const _gga = 'GNGGA,101500.00,0724.0000000,N,00354.0000000,E,4,24,0.6,212.000,M,23.000,M,1.0,0001';
const _gst = 'GNGST,101500.00,0.012,0.009,0.008,20.0,0.006,0.008,0.017';

Future<void> until(bool Function() ready) async {
  final watch = Stopwatch()..start();
  while (!ready()) {
    if (watch.elapsed > const Duration(seconds: 5)) fail('Timed out waiting.');
    await Future<void>.delayed(const Duration(milliseconds: 10));
  }
}

/// A caster that gives [reply] to each request, and records what it was sent.
class FakeCaster {
  FakeCaster(this.reply);
  final List<int> reply;
  final heard = StringBuffer();
  var connections = 0;
  late final ServerSocket server;
  Socket? client;

  Future<NtripSettings> start() async {
    server = await ServerSocket.bind(InternetAddress.loopbackIPv4, 0);
    addTearDown(server.close);
    server.listen((s) {
      connections++;
      client = s;
      var answered = false;
      s.listen((d) {
        heard.write(latin1.decode(d));
        if (!answered && heard.toString().contains('\r\n\r\n')) {
          answered = true;
          s.add(reply);
        }
      }, onError: (_) {});
    });
    return NtripSettings(host: '127.0.0.1', port: server.port, mountPoint: 'IBADAN', user: 'ade', password: 'secret');
  }
}

void main() {
  test('corrections flow from the caster through the app to a Wi-Fi receiver', () async {
    final corrections = [0xD3, 0x00, 0x04, 1, 2, 3, 4];
    final caster = FakeCaster([...ascii.encode('ICY 200 OK\r\n'), ...corrections]);
    final settings = await caster.start();

    final receiver = await ServerSocket.bind(InternetAddress.loopbackIPv4, 0);
    addTearDown(receiver.close);
    final arrived = <int>[];
    Socket? receiverSide;
    receiver.listen((s) {
      receiverSide = s;
      s.add(ascii.encode(NmeaReader.frame(_gga) + NmeaReader.frame(_gst)));
      s.listen(arrived.addAll, onError: (_) {});
    });

    final storage = MemorySessionStorage();
    final equipment = SurveyEquipment(storage);
    addTearDown(equipment.dispose);
    await equipment.use(await WifiLink.connect('127.0.0.1', receiver.port));
    await until(() => equipment.latest != null);
    expect(equipment.method, SurveyMethod.rtkReceiver);

    await equipment.startCorrections(settings);
    await until(() => arrived.length >= corrections.length && caster.heard.toString().contains('GNGGA'));
    expect(arrived, corrections);
    expect(caster.heard.toString(), startsWith('GET /IBADAN HTTP/1.0\r\n'));
    expect(caster.heard.toString(), contains('Authorization: Basic ${base64Encode(utf8.encode('ade:secret'))}\r\n'));
    expect(equipment.corrections, NtripState.streaming);
    expect(equipment.correctionSource, '127.0.0.1:${settings.port}/IBADAN');

    // The receiver is switched off.
    receiverSide!.destroy();
    await until(() => !equipment.isConnected);
    expect(equipment.lostMessage, contains('was lost'));
    expect(equipment.corrections, NtripState.off);

    final reopened = SurveyEquipment(storage);
    await reopened.restore();
    expect(reopened.ntrip!.source, settings.source);
  });

  Future<(NtripState, String?, FakeCaster)> answer(String reply) async {
    final caster = FakeCaster(ascii.encode(reply));
    final done = Completer<(NtripState, String?)>();
    final client = NtripClient(await caster.start(), latestGga: () => null, onCorrections: (_) {}, onState: (s, m) {
      if (s != NtripState.connecting && !done.isCompleted) done.complete((s, m));
    })
      ..start();
    final (s, m) = await done.future;
    await client.stop();
    return (s, m, caster);
  }

  test('a wrong password or mount point is explained and not retried', () async {
    final (s1, m1, _) = await answer('HTTP/1.0 401 Unauthorized\r\n\r\n');
    expect([s1, m1], [NtripState.refused, contains('password')]);
    final (s2, m2, _) = await answer('SOURCETABLE 200 OK\r\n\r\n');
    expect([s2, m2], [NtripState.refused, contains('IBADAN')]);
    final (s3, _, _) = await answer('HTTP/1.1 200 OK\r\nContent-Type: text/html\r\n\r\n<html>');
    expect(s3, NtripState.refused);
    final (s4, _, _) = await answer('HTTP/1.1 200 OK\r\nContent-Type: gnss/data\r\n\r\n');
    expect(s4, NtripState.streaming);
  });

  test('a dropped caster is tried again', () async {
    final caster = FakeCaster(ascii.encode('ICY 200 OK\r\n\r\n'));
    final settings = await caster.start();
    final states = <NtripState>[];
    final got = <int>[];
    final client = NtripClient(settings,
        latestGga: () => null, onCorrections: got.addAll, onState: (s, _) => states.add(s), retryAfter: const Duration(milliseconds: 20))
      ..start();
    await until(() => states.contains(NtripState.streaming));
    expect(got, isEmpty, reason: 'the blank line after ICY is not data');
    caster.heard.clear();
    caster.client!.destroy();
    await until(() => caster.connections == 2 && states.last == NtripState.streaming);
    expect(states, contains(NtripState.retrying));
    await client.stop();
  });

  test('the practice receiver goes through the real reader and measures its own plot', () async {
    final link = PracticeLink('Practice', PracticeLink.rectangle(7.4, 3.9, 18.288, 36.576), interval: const Duration(milliseconds: 1), seed: 1);
    final reader = NmeaReader();
    final fixes = link.bytes.expand((Uint8List b) => reader.add(b)).asBroadcastStream();
    final corners = <GeoPoint>[];
    for (var i = 0; i < 4; i++) {
      final readings = await fixes.take(5).toList();
      expect(PointAverager(SurveyMethod.practice)..add(readings.first), isA<PointAverager>().having((a) => a.problem, 'problem', isNull));
      corners.add(readings.last.position);
      link.walkOn();
    }
    await link.close();
    expect(BoundaryFigure(corners).squareMetres, closeTo(668.9, 1));
  });
}
