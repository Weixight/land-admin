import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../api/models.dart';
import '../api/sales_models.dart';
import '../format.dart';
import '../state/session.dart';
import '../theme.dart';
import '../widgets/ui.dart';

/// The day's start: money received, the common jobs, and what is waiting.
class HomeScreen extends StatefulWidget {
  const HomeScreen({super.key});

  @override
  State<HomeScreen> createState() => _HomeScreenState();
}

class _HomeScreenState extends State<HomeScreen> {
  WorkWaiting? _work;
  double? _received;
  List<Payment> _latest = const [];
  bool _offline = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Workspace? get _workspace => context.read<Session>().workspace;

  Future<void> _load() async {
    final api = context.read<ApiClient>();
    final seesSales = _workspace?.hasAnyRole(Roles.seesSales) ?? false;
    try {
      final work = await api.work();
      final received = seesSales ? await api.receivedThisMonth() : null;
      final latest = seesSales ? await api.payments(take: 5) : const <Payment>[];
      if (!mounted) return;
      setState(() {
        _work = work;
        _received = received;
        _latest = latest;
        _offline = false;
        _error = null;
      });
    } on ApiException catch (e) {
      // The jobs below that need no network still work.
      if (mounted) {
        setState(() {
          _offline = e.isOffline;
          _error = e.isOffline ? null : e.message;
        });
      }
    }
  }

  Future<void> _open(String path) async {
    await context.push(path);
    if (mounted) await _load();
  }

  void _onTheMap(String then) {
    say(context, 'Tap a plot, then “$then”.');
    context.go('/land');
  }

  @override
  Widget build(BuildContext context) {
    final session = context.watch<Session>(), workspace = session.workspace, user = session.auth?.user;
    if (workspace == null || user == null) return const Scaffold();
    final sells = workspace.hasAnyRole(Roles.sells), seesSales = workspace.hasAnyRole(Roles.seesSales), measures = workspace.hasAnyRole(Roles.measuresLand);
    final now = DateTime.now(), work = _work;
    final jobs = <(String, IconData, Hue, VoidCallback)>[
      if (sells) ('Allot land', Icons.assignment_outlined, Hue.plum, () => _onTheMap('Allot this land')),
      if (sells) ('Record payment', Icons.payments_outlined, Hue.gold, () => _open('/record-payment')),
      if (measures) ('Measure land', Icons.gps_fixed, Hue.teal, () => context.go('/survey')),
      ('Find a corner', Icons.place_outlined, Hue.land, () => _onTheMap('Find its corners')),
      if (measures) ('Photograph a plan', Icons.photo_camera_outlined, Hue.teal, () => _open('/plans/new')),
      if (seesSales) ('Subscribers', Icons.people_outline, Hue.plum, () => context.go('/more/subscribers')),
      if (seesSales && !sells) ('Allocations', Icons.assignment_outlined, Hue.plum, () => context.go('/more/allocations')),
      if (seesSales && !sells) ('Overdue', Icons.schedule, Hue.red, () => context.go('/more/overdue')),
    ];
    return Scaffold(
      body: RefreshIndicator(
        onRefresh: _load,
        child: ListView(padding: EdgeInsets.zero, children: [
          Stack(children: [
            // The jobs card hangs over the lower edge of the plum.
            const Positioned.fill(
              bottom: 70,
              child: DecoratedBox(decoration: BoxDecoration(color: Palette.plumDeep, borderRadius: BorderRadius.vertical(bottom: Radius.circular(24)))),
            ),
            SafeArea(
              bottom: false,
              child: _wide(Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                const SizedBox(height: 14),
                Row(children: [
                  Expanded(
                    child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Text(workspace.tenant.name, style: const TextStyle(color: Color(0xFFDCCBE4))),
                      Text(greeting(now), style: Type.h2.copyWith(color: Colors.white)),
                    ]),
                  ),
                  Semantics(
                    label: 'Your account',
                    button: true,
                    child: InkWell(key: const Key('account'), customBorder: const CircleBorder(), onTap: () => context.go('/more/account'), child: Avatar(user.fullName, size: 46)),
                  ),
                ]),
                if (_received case final r?) ...[
                  const SizedBox(height: 18),
                  Text('Received in ${monthName(now)}', style: const TextStyle(color: Color(0xFFDCCBE4))),
                  Text(shortNaira(r), style: Type.big.copyWith(color: Colors.white)),
                ],
                const SizedBox(height: 18),
                Panel(padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 10), [
                  LayoutBuilder(
                    builder: (_, box) => Wrap(children: [
                      for (final (name, icon, hue, go) in jobs)
                        SizedBox(
                          width: box.maxWidth / 3,
                          child: InkWell(
                            key: Key('job-$name'),
                            borderRadius: BorderRadius.circular(12),
                            onTap: go,
                            child: Padding(
                              padding: const EdgeInsets.symmetric(horizontal: 4, vertical: 10),
                              child: Column(spacing: 7, children: [
                                IconTile(icon, hue, size: 46),
                                Text(name, textAlign: TextAlign.center, style: const TextStyle(fontSize: 14, fontWeight: FontWeight.w600, height: 1.2)),
                              ]),
                            ),
                          ),
                        ),
                    ]),
                  ),
                ]),
              ])),
            ),
          ]),
          const SizedBox(height: 14),
          _wide(Column(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 14, children: [
            if (_offline) const Notice('No network. You can still measure and find corners.', tone: Tone.warn),
            if (_error != null) ...[Problem(_error), OutlinedButton(onPressed: _load, child: const Text('Try again'))],
            if (work == null && !_offline && _error == null) const LinearProgressIndicator(),
            if (work != null) _waiting(work),
            if (_latest.isNotEmpty)
              Panel([
                Row(children: [const Expanded(child: Text('Latest payments', style: Type.h3)), TextButton(onPressed: () => context.go('/payments'), child: const Text('All'))]),
                for (final p in _latest)
                  OpenRow(
                      leading: Avatar(p.payer),
                      title: p.payer,
                      about: p.isCancelled ? 'Cancelled' : '${day(p.paidOn)}\n${p.landReferences.first}${p.landReferences.length > 1 ? ' and ${p.landReferences.length - 1} more' : ''}',
                      trailing: Text(naira(p.amount), style: Type.bold.copyWith(decoration: p.isCancelled ? TextDecoration.lineThrough : null)),
                      onTap: () => context.go('/payments')),
              ]),
            const SizedBox(height: 10),
          ])),
        ]),
      ),
    );
  }

  static Widget _wide(Widget child) =>
      Center(child: ConstrainedBox(constraints: const BoxConstraints(maxWidth: 640), child: Padding(padding: const EdgeInsets.symmetric(horizontal: 16), child: child)));

  Widget _waiting(WorkWaiting w) => Panel([
        const Text('Waiting for you', style: Type.h3),
        if (w.isEmpty) const Padding(padding: EdgeInsets.symmetric(vertical: 10), child: Text('Nothing is waiting for you.', style: Type.mute)),
        if (w.ready > 0)
          OpenRow(
              leading: const IconTile(Icons.check, Hue.land),
              title: '${count(w.ready, 'reservation')} fully paid',
              about: 'Ready to be allotted: ${w.readyNames.join(', ')}',
              onTap: () => context.go('/more/allocations?status=Ready')),
        if (w.surveys > 0)
          OpenRow(leading: const IconTile(Icons.verified_user_outlined, Hue.teal), title: '${count(w.surveys, 'survey')} to check and sign', about: w.surveyLands.join(', '), onTap: () => context.go('/survey')),
        if (w.overdue > 0)
          OpenRow(
              leading: const IconTile(Icons.schedule, Hue.red),
              title: count(w.overdue, 'allocation is overdue', 'allocations are overdue'),
              about: 'The most: ${w.mostOverdueName}, ${naira(w.mostOverdue)}',
              onTap: () => context.go('/more/overdue')),
        for (final p in w.plans.take(3))
          OpenRow(leading: const IconTile(Icons.description_outlined, Hue.gold), title: '${p.land} has only a paper plan', about: 'Finish it so plots can be drawn and sold', onTap: () => _open('/plans/${p.id}')),
      ]);
}
