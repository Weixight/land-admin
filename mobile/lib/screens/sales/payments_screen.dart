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

/// Money the estate has already received, newest first.
class PaymentsScreen extends StatefulWidget {
  const PaymentsScreen({super.key});

  @override
  State<PaymentsScreen> createState() => _PaymentsScreenState();
}

class _PaymentsScreenState extends State<PaymentsScreen> {
  static const _page = 30;

  final _search = TextEditingController();
  List<Payment>? _payments;
  int _take = _page;
  String? _openId, _error;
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
      final found = await context.read<ApiClient>().payments(search: search, take: _take);
      if (!mounted || search != _search.text.trim()) return;
      setState(() {
        _payments = found;
        _error = null;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  void _soon() {
    _wait?.cancel();
    _take = _page;
    _wait = Timer(const Duration(milliseconds: 350), _load);
  }

  @override
  Widget build(BuildContext context) {
    final sells = context.watch<Session>().workspace?.hasAnyRole(Roles.sells) ?? false;
    final payments = _payments;
    return Scaffold(
      body: PageBody(onRefresh: _load, children: [
        const Text('Payments', style: Type.h1),
        if (sells)
          FilledButton(
              key: const Key('record'),
              onPressed: () async {
                final id = await context.push<String>('/record-payment');
                if (!mounted) return;
                _openId = id ?? _openId;
                await _load();
              },
              style: FilledButton.styleFrom(backgroundColor: Palette.ochre, foregroundColor: Palette.ink),
              child: const Row(mainAxisAlignment: MainAxisAlignment.center, spacing: 8, children: [Icon(Icons.add), Flexible(child: Text('Record payment'))])),
        Field('Search payer, land or reference', _search, key: const Key('search'), keyboard: TextInputType.visiblePassword, onChanged: (_) => _soon()),
        Problem(_error),
        if (payments == null && _error == null) const LinearProgressIndicator(),
        if (payments != null)
          Panel([
            for (final p in payments) _row(p),
            if (payments.isEmpty) Text(_search.text.trim().isEmpty ? 'No payment is recorded yet.' : 'No payment matches that search.', style: Type.mute),
            if (payments.length >= _take)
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

  Widget _row(Payment p) {
    final open = p.id == _openId;
    final crossed = p.isCancelled ? TextDecoration.lineThrough : null;
    return Semantics(
      expanded: open,
      child: InkWell(
        onTap: () => setState(() => _openId = open ? null : p.id),
        child: Container(
          padding: const EdgeInsets.symmetric(vertical: 12),
          decoration: const BoxDecoration(border: Border(bottom: BorderSide(color: Palette.line))),
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 10, children: [
            Row(spacing: 12, children: [
              Avatar(p.payer),
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(p.payer, style: Type.bold),
                  Text('${day(p.paidOn)}\n${p.landReferences.join(', ')}', style: Type.mute),
                  if (p.isCancelled) const Text('Cancelled', style: TextStyle(color: Palette.error, fontWeight: FontWeight.w600)),
                ]),
              ),
              Text(naira(p.amount), style: Type.bold.copyWith(decoration: crossed)),
            ]),
            if (open)
              Container(
                padding: const EdgeInsets.fromLTRB(14, 4, 14, 14),
                decoration: BoxDecoration(color: Palette.panel, borderRadius: BorderRadius.circular(12)),
                child: Facts(bare: true, [
                  ('Method', methodName(p.method)),
                  if (p.bank != null) ('Paid from', p.bank!),
                  ('Reference', p.reference ?? 'None'),
                  ('For', p.subscriberName),
                  if (p.relationship != null && p.payer != p.subscriberName) ('Relation to subscriber', p.relationship!),
                  if (p.payerPhone != null) ('Payer\'s phone', p.payerPhone!),
                  ('Proof', p.hasProof ? 'Attached, open it on the web' : 'None attached'),
                  if (p.cancelReason != null) ('Why it was cancelled', p.cancelReason!),
                ]),
              ),
          ]),
        ),
      ),
    );
  }
}
