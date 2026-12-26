import 'dart:async';

import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../api/api_client.dart';
import '../../api/models.dart';
import '../../api/sales_models.dart';
import '../../format.dart';
import '../../state/session.dart';
import '../../theme.dart';
import '../../widgets/ui.dart';

/// Everyone who holds or has held land in the estate.
class SubscribersScreen extends StatefulWidget {
  const SubscribersScreen({super.key});

  @override
  State<SubscribersScreen> createState() => _SubscribersScreenState();
}

class _SubscribersScreenState extends State<SubscribersScreen> {
  static const _page = 50;

  final _search = TextEditingController();
  List<Subscriber>? _people;
  int _take = _page;
  String? _error;
  Timer? _wait;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _wait?.cancel();
    _search.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    final search = _search.text.trim();
    try {
      final found = await context.read<ApiClient>().subscribers(search: search, take: _take);
      if (!mounted || search != _search.text.trim()) return;
      setState(() {
        _people = found;
        _error = null;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  @override
  Widget build(BuildContext context) {
    final people = _people;
    return Scaffold(
      body: PageBody(onRefresh: _load, children: [
        const Text('Subscribers', style: Type.h1),
        Field('Search by name, phone or plot', _search, key: const Key('search'), keyboard: TextInputType.visiblePassword, onChanged: (_) {
          _wait?.cancel();
          _take = _page;
          _wait = Timer(const Duration(milliseconds: 350), _load);
        }),
        Problem(_error),
        if (people == null && _error == null) const LinearProgressIndicator(),
        if (people != null)
          Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            for (final p in people)
              OpenRow(
                title: p.name,
                about: p.parcelCount == 0 ? 'No land, ${p.phone}' : '${p.parcelCount} ${p.parcelCount == 1 ? 'piece' : 'pieces'}, ${sizeOf(p.squareMetres)}\n${p.phone}',
                trailing: p.state == null ? null : StateLabel(p.state!),
                onTap: () async {
                  await context.push('/subscribers/${p.id}');
                  if (mounted) await _load();
                },
              ),
            if (people.isEmpty) Text(_search.text.trim().isEmpty ? 'Nobody yet. Add a subscriber when you allot their land.' : 'No subscriber matches that search.', style: Type.mute),
            if (people.length >= _take)
              TextButton(
                  onPressed: () {
                    _take += _page;
                    _load();
                  },
                  child: const Text('Show more')),
          ]),
      ]),
    );
  }
}

/// One subscriber: how to reach them, the land they hold and how it is being paid for.
class SubscriberScreen extends StatefulWidget {
  const SubscriberScreen({super.key, required this.subscriberId});
  final String subscriberId;

  @override
  State<SubscriberScreen> createState() => _SubscriberScreenState();
}

class _SubscriberScreenState extends State<SubscriberScreen> {
  Subscriber? _person;
  List<Allocation> _land = const [];
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final (person, land) = await context.read<ApiClient>().subscriber(widget.subscriberId);
      if (!mounted) return;
      setState(() {
        _person = person;
        _land = land.where((a) => !a.isCancelled).toList();
        _error = null;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  /// Allots reserved land. If money is still owed, staff say yes to that first.
  Future<void> _allot(Allocation a) async {
    final owes = a.balance > 0;
    if (!await confirm(context,
        title: 'Allot ${parcelNames(a.parcels)}?',
        about: owes ? '${naira(a.balance)} is still to be paid. The balance stays on the record.' : 'It is fully paid for.',
        yes: owes ? 'Allot it anyway' : 'Allot it',
        no: 'Not yet')) {
      return;
    }
    if (!mounted) return;
    try {
      await context.read<ApiClient>().confirmAllocation(a.id, despiteBalance: owes);
      if (mounted) say(context, 'The land is now allotted.');
    } on ApiException catch (e) {
      if (mounted) say(context, e.message);
    }
    if (mounted) await _load();
  }

  @override
  Widget build(BuildContext context) {
    final p = _person;
    final sells = context.watch<Session>().workspace?.hasAnyRole(Roles.sells) ?? false;
    return Scaffold(
      body: PageBody(back: 'Back', onRefresh: _load, gap: 18, children: [
        if (p == null)
          _error == null ? const LinearProgressIndicator() : Problem(_error)
        else ...[
          Text(p.name, style: Type.h1),
          Facts([
            ('Phone', p.phone),
            if (p.email != null) ('Email', p.email!),
            if (p.address != null) ('Address', p.address!),
            if (p.kinName != null || p.kinPhone != null) ('Next of kin', [p.kinName, p.kinPhone].nonNulls.join('\n')),
          ]),
          if (_land.isEmpty) const Text('They hold no land now.', style: Type.mute),
          for (final a in _land)
            Container(
              padding: const EdgeInsets.all(16),
              decoration: BoxDecoration(color: Palette.panel, borderRadius: BorderRadius.circular(8)),
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 10, children: [
                Row(spacing: 8, children: [Expanded(child: Text(parcelNames(a.parcels), style: Type.h3)), StateLabel(a.state)]),
                Text('${a.parcels.first.estateName}, ${sizeOf(a.squareMetres)}. ${a.status}.'),
                PaidBar(a.share, paid: naira(a.paid), left: naira(a.balance < 0 ? 0 : a.balance)),
                Facts([('Payment plan', paymentPlan(a)), ('Next payment', nextPayment(a))]),
                if (sells && a.balance > 0)
                  FilledButton(
                      onPressed: () async {
                        await context.push('/record-payment?allocation=${a.id}');
                        if (mounted) await _load();
                      },
                      child: const Text('Record payment')),
                Row(spacing: 8, children: [
                  Expanded(child: OutlinedButton(onPressed: () => context.go('/land?estate=${a.parcels.first.estateId}&plot=${a.parcels.first.landId}'), child: const Text('Show on the map', textAlign: TextAlign.center))),
                  if (sells && a.status == 'Reserved') Expanded(child: OutlinedButton(key: const Key('allot-reserved'), onPressed: () => _allot(a), child: const Text('Allot it', textAlign: TextAlign.center))),
                ]),
              ]),
            ),
        ],
      ]),
    );
  }
}
