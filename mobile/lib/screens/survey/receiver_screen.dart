import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../survey/gnss_fix.dart';
import '../../survey/links/bluetooth_links.dart';
import '../../survey/links/practice_link.dart';
import '../../survey/links/receiver_link.dart';
import '../../survey/ntrip_client.dart';
import '../../survey/survey_equipment.dart';
import '../../survey/title_grade.dart';
import '../../theme.dart';
import '../../widgets/ui.dart';

/// Connects a survey receiver of any make, and its corrections. Or goes on with the phone's own GPS. Pops true once
/// there is something to measure with.
class ReceiverScreen extends StatefulWidget {
  const ReceiverScreen({super.key, this.next});

  /// The land to be measured next, if this page was opened to measure one.
  final String? next;

  @override
  State<ReceiverScreen> createState() => _ReceiverScreenState();
}

class _ReceiverScreenState extends State<ReceiverScreen> {
  static const _bluetooth = BluetoothReceivers();

  final _host = TextEditingController(text: '192.168.42.1');
  final _port = TextEditingController(text: '9001');
  final _casterHost = TextEditingController();
  final _casterPort = TextEditingController(text: '2101');
  final _mount = TextEditingController();
  final _user = TextEditingController();
  final _password = TextEditingController();
  final _height = TextEditingController();

  final _found = <FoundReceiver>[];
  StreamSubscription<FoundReceiver>? _scan;
  String? _error;
  String? _connecting;

  @override
  void initState() {
    super.initState();
    final e = context.read<SurveyEquipment>();
    _height.text = '${e.antennaHeight}';
    if (e.ntrip case final n?) {
      _casterHost.text = n.host;
      _casterPort.text = '${n.port}';
      _mount.text = n.mountPoint;
      _user.text = n.user;
      _password.text = n.password;
    }
  }

  @override
  void dispose() {
    _scan?.cancel();
    for (final c in [_host, _port, _casterHost, _casterPort, _mount, _user, _password, _height]) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _look() async {
    await _scan?.cancel();
    setState(() {
      _found.clear();
      _error = null;
    });
    try {
      final paired = await _bluetooth.paired();
      if (!mounted) return;
      setState(() => _found.addAll(paired));
      _scan = _bluetooth.nearby().listen((r) => setState(() => _found.add(r)), onError: (Object e) => setState(() => _error = '$e'));
      setState(() {});
    } on LinkException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _connect(String name, Future<ReceiverLink> Function() open) async {
    final equipment = context.read<SurveyEquipment>();
    setState(() {
      _connecting = name;
      _error = null;
    });
    await _scan?.cancel();
    _scan = null;
    try {
      await equipment.use(await open());
    } on LinkException catch (e) {
      _error = e.message;
    } finally {
      if (mounted) setState(() => _connecting = null);
    }
  }

  void _corrections() {
    final port = int.tryParse(_casterPort.text.trim());
    if (_casterHost.text.trim().isEmpty || _mount.text.trim().isEmpty || port == null || port < 1 || port > 65535) {
      setState(() => _error = 'Enter the service\'s address, port and mount point.');
      return;
    }
    setState(() => _error = null);
    context.read<SurveyEquipment>().startCorrections(NtripSettings(
        host: _casterHost.text.trim(), port: port, mountPoint: _mount.text.trim(), user: _user.text.trim(), password: _password.text));
  }

  @override
  Widget build(BuildContext context) {
    final e = context.watch<SurveyEquipment>();
    return Scaffold(
      body: PageBody(
        back: widget.next == null ? 'Back to survey' : 'Back',
        bottom: e.isReady
            ? FilledButton(key: const Key('receiver-done'), onPressed: () => context.pop(true), child: Text(widget.next == null ? 'Done' : 'Start measuring: ${widget.next}'))
            : null,
        children: [
          const Text('Connect the survey device', style: Type.h1),
          if (e.lostMessage != null) Notice(e.lostMessage!, tone: Tone.bad),
          if (_error != null) Notice(_error!, tone: Tone.bad),
          if (_connecting != null) ...[Text('Connecting to $_connecting'), const LinearProgressIndicator()],
          ...e.isConnected ? _connected(e) : _choices(e),
        ],
      ),
    );
  }

  static const _gap = SizedBox(height: 12);

  Widget _part(String title, List<Widget> children) => Container(
        padding: const EdgeInsets.all(16),
        decoration: BoxDecoration(color: Palette.panel, borderRadius: BorderRadius.circular(8)),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [Text(title, style: Type.h3), const SizedBox(height: 4), ...children]),
      );

  List<Widget> _choices(SurveyEquipment e) => [
        const Text('Turn the receiver on and keep it near the phone. Any brand works if it supports RTK and sends NMEA positions.'),
        _part('Bluetooth', [
          Text(BluetoothReceivers.hasClassic
              ? 'Pair the receiver in the phone\'s Bluetooth settings first, then find it here.'
              : 'iPhones can only use receivers with Bluetooth Low Energy. For others, use Wi-Fi.'),
          _gap,
          OutlinedButton(onPressed: _connecting == null ? _look : null, child: const Text('Find receivers')),
          for (final r in _found)
            OpenRow(
              title: r.name,
              about: r.isLowEnergy ? 'Nearby, Low Energy' : 'Paired with this phone',
              trailing: const Text('Connect', style: Type.bold),
              onTap: _connecting == null ? () => _connect(r.name, () => _bluetooth.connect(r)) : null,
            ),
          if (_scan != null) const Padding(padding: EdgeInsets.only(top: 8), child: LinearProgressIndicator()),
        ]),
        _part('Wi-Fi', [
          const Text('Join the receiver\'s Wi-Fi, then enter the address and port from its manual.'),
          _gap,
          Pair(Field('Address', _host, keyboard: TextInputType.url), Field('Port', _port, keyboard: TextInputType.number)),
          _gap,
          OutlinedButton(
              key: const Key('connect-wifi'),
              onPressed: _connecting == null
                  ? () => _connect('the Wi-Fi receiver', () async {
                        final port = int.tryParse(_port.text.trim());
                        if (_host.text.trim().isEmpty || port == null || port < 1 || port > 65535) throw const LinkException('Enter the receiver\'s address and port.');
                        return WifiLink.connect(_host.text.trim(), port);
                      })
                  : null,
              child: const Text('Connect over Wi-Fi')),
        ]),
        _part('No receiver?', [
          const Text('The phone\'s own GPS is only accurate to about 3 to 5 metres. Use it to look around, never for a title survey.'),
          _gap,
          e.usesPhone
              ? const Notice('Phone GPS is chosen.', tone: Tone.good)
              : OutlinedButton(key: const Key('use-phone'), onPressed: e.usePhone, child: const Text('Use phone GPS')),
          if (kDebugMode) ...[
            _gap,
            const Text('Or practise with made-up positions. These surveys are never title-grade.'),
            _gap,
            Pair(
              OutlinedButton(key: const Key('practice-plot'), onPressed: () => _connect('practice', () async => PracticeLink.plot()), child: const Text('Practise on a plot', textAlign: TextAlign.center)),
              OutlinedButton(key: const Key('practice-estate'), onPressed: () => _connect('practice', () async => PracticeLink.estate()), child: const Text('Practise on an estate', textAlign: TextAlign.center)),
            ),
          ],
        ]),
      ];

  List<Widget> _connected(SurveyEquipment e) {
    final fix = e.latest;
    final problem = fix == null ? null : TitleGrade.problemWith(fix);
    return [
      _part(e.link!.name, [
        Fact('Position', fix?.quality.label ?? 'Waiting for data'),
        if (fix != null && fix.quality != FixQuality.none) ...[
          Fact('Accuracy', fix.horizontalAccuracy == null ? 'Not sent' : '${(fix.horizontalAccuracy! * 100).toStringAsFixed(1)} cm'),
          Fact('Satellites', '${fix.satellites}'),
          Fact('Correction signal', fix.correctionAge == null ? 'None' : '${fix.correctionAge!.toStringAsFixed(0)} s old'),
        ],
      ]),
      if (fix != null)
        problem != null
            ? Notice(problem, tone: Tone.warn)
            : e.isPractice
                ? const Notice('Good readings. You can start practising.', tone: Tone.good)
                : const Notice('Good enough for a title survey.', tone: Tone.good),
      if (e.isPractice) const Notice('These positions are made up.', tone: Tone.warn),
      Field('Antenna height above the ground (m)', _height, keyboard: Field.decimal, onChanged: (v) {
        final metres = double.tryParse(v);
        if (metres != null && metres >= 0 && metres <= 10) e.setAntennaHeight(metres);
      }),
      if (!e.isPractice)
        _part('Corrections', [
          const Text('Needed for centimetre accuracy. Skip this if the receiver gets them by radio or its own SIM.'),
          _gap,
          if (e.corrections == NtripState.off || e.corrections == NtripState.refused) ...[
            if (e.correctionsMessage != null) ...[Problem(e.correctionsMessage), _gap],
            Pair(Field('Service address (NTRIP)', _casterHost, keyboard: TextInputType.url), Field('Port', _casterPort, keyboard: TextInputType.number)),
            _gap,
            Field('Mount point', _mount, keyboard: TextInputType.visiblePassword),
            _gap,
            Pair(Field('User name', _user, keyboard: TextInputType.visiblePassword), Field('Password', _password, secret: true)),
            _gap,
            OutlinedButton(onPressed: _corrections, child: const Text('Start corrections')),
          ] else ...[
            Notice(e.corrections == NtripState.streaming ? 'Receiving from ${e.ntrip!.source}' : e.correctionsMessage ?? 'Connecting to ${e.ntrip!.host}',
                tone: e.corrections == NtripState.streaming ? Tone.good : Tone.warn),
            TextButton(onPressed: e.stopCorrections, child: const Text('Stop corrections')),
          ],
        ]),
      TextButton(onPressed: e.disconnect, child: const Text('Disconnect')),
    ];
  }
}
