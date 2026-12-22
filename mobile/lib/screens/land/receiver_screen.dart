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
import '../../widgets/form_page.dart';
import '../../widgets/survey_widgets.dart';

/// Connects a survey receiver of any make, and its corrections.
class ReceiverScreen extends StatefulWidget {
  const ReceiverScreen({super.key});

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
      appBar: AppBar(title: const Text('Survey receiver')),
      body: CardList(children: [
        if (e.lostMessage != null) Notice(e.lostMessage!, tone: Tone.bad),
        if (_error != null) Notice(_error!, tone: Tone.bad),
        if (_connecting != null) ...[Text('Connecting to $_connecting'), const LinearProgressIndicator()],
        ...e.isConnected ? _connected(e) : _choices(),
      ]),
    );
  }

  List<Widget> _choices() => [
        const Text('Works with any receiver that sends NMEA positions. Switch it on and keep it close.'),
        Card(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              Text('Bluetooth', style: Theme.of(context).textTheme.titleMedium),
              const SizedBox(height: 4),
              Text(BluetoothReceivers.hasClassic
                  ? 'Pair the receiver in the phone\'s Bluetooth settings first, then find it here.'
                  : 'iPhones can only use receivers with Bluetooth Low Energy. For others, use Wi-Fi.'),
              const SizedBox(height: 12),
              OutlinedButton.icon(onPressed: _connecting == null ? _look : null, icon: const Icon(Icons.bluetooth_searching), label: const Text('Find receivers')),
              for (final r in _found)
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  title: Text(r.name),
                  subtitle: Text(r.isLowEnergy ? 'Nearby, Low Energy' : 'Paired with this phone'),
                  trailing: const Icon(Icons.link),
                  onTap: _connecting == null ? () => _connect(r.name, () => _bluetooth.connect(r)) : null,
                ),
              if (_scan != null) const Padding(padding: EdgeInsets.only(top: 8), child: LinearProgressIndicator()),
            ]),
          ),
        ),
        Card(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              Text('Wi-Fi', style: Theme.of(context).textTheme.titleMedium),
              const SizedBox(height: 4),
              const Text('Join the receiver\'s Wi-Fi, then enter the address and port from its manual.'),
              const SizedBox(height: 12),
              _addressRow(_host, 'Address', _port),
              const SizedBox(height: 12),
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
          ),
        ),
        if (kDebugMode)
          Card(
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                Text('No receiver yet?', style: Theme.of(context).textTheme.titleMedium),
                const SizedBox(height: 4),
                const Text('Practise with made-up positions. These surveys are never title-grade.'),
                const SizedBox(height: 12),
                OutlinedButton(key: const Key('practice-plot'), onPressed: () => _connect('practice', () async => PracticeLink.plot()), child: const Text('Practise on one plot')),
                const SizedBox(height: 8),
                OutlinedButton(key: const Key('practice-estate'), onPressed: () => _connect('practice', () async => PracticeLink.estate()), child: const Text('Practise on a whole estate')),
              ]),
            ),
          ),
      ];

  Widget _addressRow(TextEditingController host, String label, TextEditingController port) => Row(children: [
        Expanded(flex: 3, child: TextField(controller: host, autocorrect: false, keyboardType: TextInputType.url, decoration: InputDecoration(labelText: label))),
        const SizedBox(width: 12),
        Expanded(child: TextField(controller: port, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'Port'))),
      ]);

  List<Widget> _connected(SurveyEquipment e) {
    final fix = e.latest;
    final problem = fix == null ? null : TitleGrade.problemWith(fix);
    return [
      FactsCard(title: e.link!.name, rows: [
        ('Position', fix?.quality.label ?? 'Waiting for data'),
        if (fix != null && fix.quality != FixQuality.none) ...[
          ('Accuracy', fix.horizontalAccuracy == null ? 'Not sent' : '${(fix.horizontalAccuracy! * 100).toStringAsFixed(1)} cm'),
          ('Satellites', '${fix.satellites}'),
          ('Age of corrections', fix.correctionAge == null ? 'None' : '${fix.correctionAge!.toStringAsFixed(0)} s'),
        ],
      ]),
      if (fix != null) problem == null ? Notice(e.isPractice ? 'Good readings. You can start practising.' : 'Ready for a title-grade survey.', tone: Tone.good) : Notice(problem, tone: Tone.warn),
      if (e.isPractice) const Notice('These positions are made up.', tone: Tone.warn),
      TextField(
        controller: _height,
        keyboardType: const TextInputType.numberWithOptions(decimal: true),
        decoration: const InputDecoration(labelText: 'Antenna height above the ground (m)'),
        onChanged: (v) {
          final metres = double.tryParse(v);
          if (metres != null && metres >= 0 && metres <= 10) e.setAntennaHeight(metres);
        },
      ),
      if (!e.isPractice)
        Card(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              Text('Corrections', style: Theme.of(context).textTheme.titleMedium),
              const SizedBox(height: 4),
              const Text('Needed for centimetre accuracy. Skip this if the receiver gets them by radio or its own SIM.'),
              const SizedBox(height: 12),
              if (e.corrections == NtripState.off || e.corrections == NtripState.refused) ...[
                ErrorText(e.correctionsMessage),
                _addressRow(_casterHost, 'Service address (NTRIP)', _casterPort),
                const SizedBox(height: 12),
                TextField(controller: _mount, autocorrect: false, decoration: const InputDecoration(labelText: 'Mount point')),
                const SizedBox(height: 12),
                TextField(controller: _user, autocorrect: false, decoration: const InputDecoration(labelText: 'User name')),
                const SizedBox(height: 12),
                TextField(controller: _password, obscureText: true, decoration: const InputDecoration(labelText: 'Password')),
                const SizedBox(height: 12),
                OutlinedButton(onPressed: _corrections, child: const Text('Start corrections')),
              ] else ...[
                Notice(
                    e.corrections == NtripState.streaming ? 'Receiving from ${e.ntrip!.source}' : e.correctionsMessage ?? 'Connecting to ${e.ntrip!.host}',
                    tone: e.corrections == NtripState.streaming ? Tone.good : Tone.warn),
                TextButton(onPressed: e.stopCorrections, child: const Text('Stop corrections')),
              ],
            ]),
          ),
        ),
      FilledButton(key: const Key('receiver-done'), onPressed: () => context.pop(), child: const Text('Done')),
      TextButton(onPressed: e.disconnect, child: const Text('Disconnect')),
    ];
  }
}
