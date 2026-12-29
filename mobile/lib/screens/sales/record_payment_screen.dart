import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';
import 'package:uuid/uuid.dart';

import '../../api/api_client.dart';
import '../../api/sales_models.dart';
import '../../format.dart';
import '../../theme.dart';
import '../../widgets/photo.dart';
import '../../widgets/ui.dart';

const _relations = ['Spouse', 'Child', 'Parent', 'Brother', 'Sister', 'Employer', 'Company', 'Agent', 'Other'];

/// Records money already paid to the company. Pops the payment's id.
class RecordPaymentScreen extends StatefulWidget {
  const RecordPaymentScreen({super.key, this.allocationId});
  final String? allocationId;

  @override
  State<RecordPaymentScreen> createState() => _RecordPaymentScreenState();
}

class _RecordPaymentScreenState extends State<RecordPaymentScreen> {
  // Made once, so that sending it twice records one payment.
  final _id = const Uuid().v4();
  final _payer = TextEditingController(), _phone = TextEditingController(), _amount = TextEditingController(), _bank = TextEditingController(), _reference = TextEditingController();
  List<Allocation>? _owing;
  late String? _allocationId = widget.allocationId;
  bool _self = true, _repeated = false, _over = false, _busy = false, _refused = false;
  String _relation = _relations.first, _method = 'BankTransfer';
  DateTime _paidOn = DateUtils.dateOnly(DateTime.now());
  Photo? _slip;
  String? _slipId, _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    for (final c in [_payer, _phone, _amount, _bank, _reference]) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _load() async {
    final api = context.read<ApiClient>();
    try {
      final all = await api.allocations();
      final owing = all.where((a) => !a.isCancelled && (a.balance > 0 || a.id == widget.allocationId)).toList();
      if (widget.allocationId case final id? when owing.every((a) => a.id != id)) owing.add((await api.allocation(id)).$1);
      owing.sort((a, b) => a.subscriberName.compareTo(b.subscriberName));
      if (mounted) {
        setState(() {
          _owing = owing;
          _error = null;
        });
      }
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Allocation? get _allocation => _owing?.where((a) => a.id == _allocationId).firstOrNull;

  Future<void> _save() async {
    final a = _allocation, amount = readMoney(_amount.text);
    final problem = a == null
        ? 'Choose what the payment is for.'
        : !_self && _payer.text.trim().isEmpty
            ? 'Enter the payer\'s full name.'
            : amount == null || amount <= 0
                ? 'Enter the amount paid.'
                : null;
    if (problem != null) return setState(() => _error = problem);
    setState(() {
      _busy = true;
      _error = null;
    });
    final api = context.read<ApiClient>();
    String? clean(TextEditingController c) => c.text.trim().isEmpty ? null : c.text.trim();
    try {
      if (_slip case final slip?) _slipId ??= await api.upload(slip.bytes, slip.name);
      final saved = await api.recordPayment(a!.id, {
        'id': _id,
        'amount': amount,
        'paidOn': isoDay(_paidOn),
        'method': _method,
        'reference': clean(_reference),
        'payer': _self
            ? {'name': a.subscriberName, 'phone': a.subscriberPhone, 'relationship': 'Subscriber', 'bank': clean(_bank)}
            : {'name': _payer.text.trim(), 'phone': clean(_phone), 'relationship': _relation, 'bank': clean(_bank)},
        'evidenceFileId': _slipId,
        'allowRepeatedReference': _repeated,
        'allowOverpayment': _over,
      });
      if (!mounted) return;
      say(context, 'Recorded ${naira(saved.amount)} from ${saved.payer}.');
      context.pop(saved.id);
    } on ApiException catch (e) {
      if (mounted) {
        setState(() {
          _error = e.message;
          _refused = e.status == 409;
        });
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _pickDay() async {
    final picked = await showDatePicker(context: context, initialDate: _paidOn, firstDate: DateTime(1960), lastDate: DateTime.now());
    if (picked != null) setState(() => _paidOn = picked);
  }

  @override
  Widget build(BuildContext context) {
    final owing = _owing, a = _allocation;
    if (owing == null || owing.isEmpty) {
      return Scaffold(
        body: PageBody(back: 'Back', children: [
          const Text('Record a payment', style: Type.h1),
          if (_error != null) ...[Problem(_error), OutlinedButton(onPressed: _load, child: const Text('Try again'))]
          else if (owing == null) const LinearProgressIndicator()
          else const Text('Nobody owes anything now. Allot land first, then record what is paid for it.'),
        ]),
      );
    }
    final after = a == null ? null : a.balance - (readMoney(_amount.text) ?? 0);
    return Scaffold(
      body: PageBody(back: 'Back', children: [
        const Column(crossAxisAlignment: CrossAxisAlignment.start, spacing: 4, children: [
          Text('Record a payment', style: Type.h1),
          Text('For money already paid. Nothing is charged here.', style: Type.small),
        ]),
        Pick('Payment is for',
            value: a?.id, hint: 'Choose the subscriber and land', options: {for (final o in owing) o.id: '${o.subscriberName}, ${parcelNames(o.parcels)}, ${o.parcels.first.estateName}'}, onChanged: (id) => setState(() => _allocationId = id)),
        if (a != null) Panel([Fact('Balance', naira(a.balance < 0 ? 0 : a.balance)), Fact('Next payment', nextPayment(a)), Fact('Left after this', after! < 0 ? '${naira(-after)} too much' : naira(after), last: true)]),
        Choices(value: _self, options: const {true: 'The subscriber paid', false: 'Someone else paid'}, onChanged: (v) => setState(() => _self = v)),
        if (!_self) ...[
          Field('Payer\'s full name', _payer, key: const Key('payer')),
          Pair(Field('Payer\'s phone', _phone, keyboard: TextInputType.phone), Pick('Relation', value: _relation, options: {for (final r in _relations) r: r}, onChanged: (r) => _relation = r!)),
        ],
        Pair(
          Field('Amount (₦)', _amount, key: const Key('amount'), keyboard: Field.decimal, onChanged: (_) => setState(() {})),
          Labelled('Date paid',
              child: OutlinedButton(
                  key: const Key('date'),
                  onPressed: _pickDay,
                  style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(50), foregroundColor: Palette.ink, side: const BorderSide(color: Palette.border)),
                  child: Text(day(_paidOn)))),
        ),
        Pair(Pick('Method', value: _method, options: paymentMethods, onChanged: (m) => setState(() => _method = m!)), Field('Bank paid from', _bank)),
        Field('Payment reference', _reference, key: const Key('reference'), hint: _method == 'Cash' || _method == 'Other' ? 'if there is one' : 'as on the slip or alert', keyboard: TextInputType.visiblePassword),
        Labelled('Photo of the slip',
            hint: 'optional',
            child: PhotoField(
                picker: context.read<PhotoPicker>(),
                photo: _slip,
                height: 140,
                onChanged: (p) => setState(() {
                      _slip = p;
                      _slipId = null;
                    }))),
        if (_refused) ...[
          _tick('This reference covers more than one allocation', _repeated, (v) => _repeated = v),
          _tick('They paid more than the balance', _over, (v) => _over = v),
        ],
        Problem(_error),
        FilledButton(key: const Key('save'), onPressed: _busy ? null : _save, child: Text(_busy ? 'Saving' : 'Save payment')),
      ]),
    );
  }

  Widget _tick(String text, bool value, void Function(bool) set) => CheckboxListTile(
      contentPadding: EdgeInsets.zero, controlAffinity: ListTileControlAffinity.leading, value: value, title: Text(text), onChanged: (v) => setState(() => set(v ?? false)));
}
