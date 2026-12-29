import 'package:flutter/services.dart';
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

/// Subscribers who are behind on their payment plan, the longest first.
class OverdueScreen extends StatefulWidget {
  const OverdueScreen({super.key});

  @override
  State<OverdueScreen> createState() => _OverdueScreenState();
}

class _OverdueScreenState extends State<OverdueScreen> {
  List<LateAllocation>? _late;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final late = await context.read<ApiClient>().overdue();
      if (!mounted) return;
      setState(() {
        _late = late;
        _error = null;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _remind(LateAllocation l) async {
    final Reminder reminder;
    try {
      reminder = await context.read<ApiClient>().reminder(l.allocation.id);
    } on ApiException catch (e) {
      if (mounted) say(context, e.message);
      return;
    }
    if (!mounted) return;
    final sent = await showModalBottomSheet<bool>(context: context, useSafeArea: true, isScrollControlled: true, builder: (_) => _ReminderSheet(l.allocation, reminder));
    if (sent == true && mounted) {
      say(context, 'The reminder is sent to ${l.allocation.subscriberName}.');
      await _load();
    }
  }

  @override
  Widget build(BuildContext context) {
    final sells = context.watch<Session>().workspace?.hasAnyRole(Roles.sells) ?? false;
    final late = _late;
    return Scaffold(
      body: PageBody(back: 'Everything else', onBack: () => context.go('/more'), onRefresh: _load, children: [
        const Text('Overdue payments', style: Type.h1),
        if (_error != null) ...[Problem(_error), OutlinedButton(onPressed: _load, child: const Text('Try again'))],
        if (late == null && _error == null) const LinearProgressIndicator(),
        if (late != null && late.isEmpty) const Panel([Text('Nobody is behind on their payments.')]),
        if (late != null && late.isNotEmpty)
          Panel([
            Text('Overdue now, from ${count(late.length, 'allocation')}'),
            Text(shortNaira(late.fold(0, (s, l) => s + l.allocation.overdue)), style: Type.big),
          ]),
        for (final l in late ?? const <LateAllocation>[])
          Panel(gap: 12, [
            Row(spacing: 12, children: [
              Avatar(l.allocation.subscriberName),
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(l.allocation.subscriberName, style: Type.bold),
                  Text('${parcelNames(l.allocation.parcels)}, ${l.allocation.parcels.first.estateName}', style: Type.mute),
                  Text(l.allocation.subscriberPhone, style: Type.mute),
                ]),
              ),
            ]),
            Wrap(alignment: WrapAlignment.spaceBetween, crossAxisAlignment: WrapCrossAlignment.center, spacing: 12, children: [
              Text(naira(l.allocation.overdue), style: Type.h3),
              Text('${count(l.daysLate, 'day')} late', style: const TextStyle(color: Palette.error, fontWeight: FontWeight.w600)),
            ]),
            if (l.remindedAt case final at?) Text('Reminded ${day(at.toLocal())}', style: Type.small),
            if (sells)
              Pair(
                OutlinedButton(
                    onPressed: () async {
                      await context.push('/record-payment?allocation=${l.allocation.id}');
                      if (mounted) await _load();
                    },
                    child: const Text('Record payment', textAlign: TextAlign.center)),
                OutlinedButton(key: Key('remind-${l.allocation.id}'), onPressed: () => _remind(l), child: const Text('Remind')),
              ),
          ]),
      ]),
    );
  }
}

/// The message, to send by SMS when the service can, or to copy into any app on this phone.
class _ReminderSheet extends StatefulWidget {
  const _ReminderSheet(this.allocation, this.reminder);
  final Allocation allocation;
  final Reminder reminder;

  @override
  State<_ReminderSheet> createState() => _ReminderSheetState();
}

class _ReminderSheetState extends State<_ReminderSheet> {
  bool _busy = false, _copied = false;
  String? _error;

  Future<void> _send() async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await context.read<ApiClient>().sendReminder(widget.allocation.id);
      if (mounted) Navigator.pop(context, true);
    } on ApiException catch (e) {
      if (mounted) {
        setState(() {
          _busy = false;
          _error = e.message;
        });
      }
    }
  }

  Future<void> _copy() async {
    await Clipboard.setData(ClipboardData(text: widget.reminder.message));
    if (mounted) setState(() => _copied = true);
  }

  @override
  Widget build(BuildContext context) {
    final r = widget.reminder;
    return SingleChildScrollView(
      padding: const EdgeInsets.fromLTRB(20, 24, 20, 24),
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, mainAxisSize: MainAxisSize.min, spacing: 14, children: [
        Text('Remind ${widget.allocation.subscriberName}', style: Type.h2),
        Text('For ${r.phone}'),
        Container(
          padding: const EdgeInsets.all(14),
          decoration: BoxDecoration(color: Palette.panel, borderRadius: BorderRadius.circular(12)),
          child: SelectableText(r.message),
        ),
        if (!r.canSend) const Notice('No SMS service is connected yet, so the app can\'t send this itself. Copy it and send it from your own phone.', tone: Tone.warn),
        if (_error != null) Problem(_error),
        if (r.canSend) FilledButton(key: const Key('send-reminder'), onPressed: _busy ? null : _send, child: Text(_busy ? 'Sending' : 'Send by SMS')),
        if (r.canSend)
          OutlinedButton(onPressed: _copy, child: Text(_copied ? 'Copied' : 'Copy the message'))
        else
          FilledButton(key: const Key('copy-reminder'), onPressed: _copy, child: Text(_copied ? 'Copied' : 'Copy the message')),
      ]),
    );
  }
}
