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
import '../../widgets/form_sheet.dart';
import '../../widgets/ui.dart';

/// The people who bring buyers, and what each is owed.
class RealtorsScreen extends StatefulWidget {
  const RealtorsScreen({super.key});

  @override
  State<RealtorsScreen> createState() => _RealtorsScreenState();
}

class _RealtorsScreenState extends State<RealtorsScreen> {
  static const _page = 50;

  final _search = TextEditingController();
  List<Realtor>? _people;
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
      final found = await context.read<ApiClient>().realtors(search: search, take: _take);
      if (!mounted || search != _search.text.trim()) return;
      setState(() {
        _people = found;
        _error = null;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _add() async {
    final api = context.read<ApiClient>();
    final name = TextEditingController(), phone = TextEditingController(), bank = TextEditingController(), number = TextEditingController(), account = TextEditingController();
    String? clean(TextEditingController c) => c.text.trim().isEmpty ? null : c.text.trim();
    final added = await showFormSheet(context,
        title: 'Add a realtor',
        action: 'Save',
        fields: (_) => Column(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 14, children: [
              Field('Full name or agency', name, key: const Key('name')),
              Field('Phone', phone, key: const Key('phone'), keyboard: TextInputType.phone),
              Field('Bank', bank, hint: 'where to pay them'),
              Field('Account number', number, keyboard: TextInputType.number),
              Field('Account name', account),
            ]),
        save: () => api.addRealtor(name: name.text.trim(), phone: phone.text.trim(), bank: clean(bank), accountNumber: clean(number), accountName: clean(account)));
    if (added && mounted) {
      say(context, 'The realtor is saved.');
      await _load();
    }
  }

  @override
  Widget build(BuildContext context) {
    final people = _people;
    final sells = context.watch<Session>().workspace?.hasAnyRole(Roles.sells) ?? false;
    return Scaffold(
      body: PageBody(back: 'Everything else', onBack: () => context.go('/more'), onRefresh: _load, children: [
        const Text('Realtors', style: Type.h1),
        if (sells) FilledButton(key: const Key('add-realtor'), onPressed: _add, child: const Text('Add realtor')),
        Field('Search by name or phone', _search, key: const Key('search'), keyboard: TextInputType.visiblePassword, onChanged: (_) {
          _wait?.cancel();
          _take = _page;
          _wait = Timer(const Duration(milliseconds: 350), _load);
        }),
        Problem(_error),
        if (people == null && _error == null) const LinearProgressIndicator(),
        if (people != null)
          Panel([
            const Text('The amount is what each is owed now.', style: Type.small),
            for (final p in people)
              OpenRow(
                leading: Avatar(p.name),
                title: p.name,
                about: '${p.isActive ? '' : 'Stopped, '}${count(p.sales, 'sale')}\n${p.phone}',
                trailing: Text(naira(p.owed), style: Type.bold),
                onTap: () async {
                  await context.push('/realtors/${p.id}');
                  if (mounted) await _load();
                },
              ),
            if (people.isEmpty) Text(_search.text.trim().isEmpty ? 'Nobody yet. Add the realtors who bring you buyers.' : 'No realtor matches that search.', style: Type.mute),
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

/// One realtor: what they earned, the sales they brought and what they were paid.
class RealtorScreen extends StatefulWidget {
  const RealtorScreen({super.key, required this.realtorId});
  final String realtorId;

  @override
  State<RealtorScreen> createState() => _RealtorScreenState();
}

class _RealtorScreenState extends State<RealtorScreen> {
  RealtorDetail? _found;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final found = await context.read<ApiClient>().realtor(widget.realtorId);
      if (!mounted) return;
      setState(() {
        _found = found;
        _error = null;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  @override
  Widget build(BuildContext context) {
    final found = _found;
    if (found == null) return Scaffold(body: PageBody(back: 'Back', onRefresh: _load, children: [_error == null ? const LinearProgressIndicator() : Problem(_error)]));
    final r = found.realtor;
    return Scaffold(
      body: PageBody(back: 'Back', onRefresh: _load, gap: 18, children: [
        Row(spacing: 14, children: [Avatar(r.name, size: 56), Expanded(child: Text(r.name, style: Type.h1))]),
        Problem(_error),
        Panel([
          const Text('Owed now'),
          Text(naira(r.owed), style: Type.big),
          Facts(bare: true, [
            ('Earned so far', naira(r.earned)),
            ('Paid to them', naira(r.paid)),
            if (r.overpaid > 0) ('Paid beyond what was earned', naira(r.overpaid)),
          ]),
        ]),
        Facts([
          ('Phone', r.phone),
          ('Bank', r.bank ?? 'Not given'),
          ('Account number', r.accountNumber ?? 'Not given'),
          if (r.accountName != null) ('Account name', r.accountName!),
        ]),
        if (found.sales.isEmpty) const Text('They have brought no sales yet.', style: Type.mute),
        for (final (a, c) in found.sales)
          Panel([
            Text(a.subscriberName, style: Type.h3),
            Text('${parcelNames(a.parcels)}, ${a.parcels.first.estateName}${a.isCancelled ? ', cancelled' : ''}', style: Type.mute),
            Facts(bare: true, [('Commission', percent(c.rate)), ('Earned', naira(c.earned)), ('Paid out', naira(c.paid)), ('Owed', naira(c.owed))]),
          ]),
        if (found.payouts.isNotEmpty)
          Panel([
            const Text('Payouts', style: Type.h3),
            for (final p in found.payouts)
              Fact('${day(p.paidOn)}\n${[methodName(p.method), ?p.reference].join(', ')}', '${naira(p.amount)}${p.isCancelled ? '\nCancelled' : ''}', last: p == found.payouts.last),
          ]),
        const Text('Payouts are recorded on the web app.', style: Type.small),
      ]),
    );
  }
}
