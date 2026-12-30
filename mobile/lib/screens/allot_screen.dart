import 'dart:async';

import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../api/land_models.dart';
import '../api/map_models.dart';
import '../api/sales_models.dart';
import '../format.dart';
import '../survey/area_units.dart';
import '../theme.dart';
import '../widgets/estate_map.dart';
import '../widgets/ui.dart';

/// Gives a plot to a subscriber, or cuts an exact size for them from open land.
class AllotScreen extends StatefulWidget {
  const AllotScreen({super.key, required this.landId});

  /// A plot, or a whole land to cut from.
  final String landId;

  @override
  State<AllotScreen> createState() => _AllotScreenState();
}

class _AllotScreenState extends State<AllotScreen> {
  final _name = TextEditingController(), _phone = TextEditingController(), _kin = TextEditingController(), _kinPhone = TextEditingController();
  final _price = TextEditingController(), _first = TextEditingController(), _months = TextEditingController();
  final _rate = TextEditingController();
  final _quantity = TextEditingController(), _usedFor = TextEditingController();
  Land? _land;
  EstateMap? _map;
  List<Subscriber> _people = const [];
  String? _personId;
  List<Realtor> _realtors = const [];
  double _usual = 0;
  String? _realtorId;
  AreaUnit _unit = AreaUnit.acre;
  CutPreview? _cut;
  Timer? _wait;
  bool _company = false, _monthly = false, _now = false, _busy = false;
  String? _error, _cutError;

  // Made before a refusal, and used again so that trying once more doesn't make it twice.
  String? _madePerson, _madePiece, _madeAllocation;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _wait?.cancel();
    for (final c in [_name, _phone, _kin, _kinPhone, _price, _first, _months, _rate, _quantity, _usedFor]) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _load() async {
    final api = context.read<ApiClient>();
    try {
      final land = LandDetail.fromJson(await api.landDetailJson(widget.landId)).land;
      final map = land.isAllotment ? null : EstateMap.fromJson(await api.mapJson(widget.landId));
      final people = await api.subscribers(take: 200);
      final realtors = (await api.realtors(take: 200)).where((r) => r.isActive).toList();
      final usual = realtors.isEmpty ? 0.0 : await api.usualCommission();
      if (mounted) {
        setState(() {
          _land = land;
          _map = map;
          _people = people;
          _realtors = realtors;
          _usual = usual;
          _error = null;
        });
      }
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  double? get _size => switch (double.tryParse(_quantity.text.replaceAll(',', '').trim())) { final q? when q.isFinite && q > 0 => q, _ => null };

  void _preview() {
    _wait?.cancel();
    setState(() {
      _cut = null;
      _cutError = null;
    });
    final size = _size, unit = _unit;
    if (size == null) return;
    _wait = Timer(const Duration(milliseconds: 500), () async {
      try {
        final cut = await context.read<ApiClient>().previewCut(widget.landId, size, unit);
        if (mounted && _size == size && _unit == unit) setState(() => _cut = cut);
      } on ApiException catch (e) {
        if (mounted && _size == size) setState(() => _cutError = e.message);
      }
    });
  }

  double? get _commission => readMoney(_rate.text.replaceAll('%', ''));

  String? _problem(bool cutting) {
    if (cutting && _size == null && _madePiece == null) return 'Enter how much land this subscriber takes.';
    if (_personId == null && _name.text.trim().isEmpty) return 'Enter the subscriber\'s name.';
    if (_personId == null && _phone.text.trim().isEmpty) return 'Enter the subscriber\'s phone number.';
    if ((readMoney(_price.text) ?? 0) <= 0) return 'Enter the agreed price.';
    if (_monthly && (int.tryParse(_months.text.trim()) ?? 0) <= 0) return 'Enter how many monthly payments there will be.';
    if (_monthly && readMoney(_first.text) == null) return 'Enter the first payment. It can be zero.';
    if (_realtorId != null && (_commission == null || _commission! > 100)) return 'Enter the commission as a percentage from 0 to 100.';
    return null;
  }

  Future<void> _save() async {
    final land = _land!, cutting = !land.isAllotment;
    final problem = _problem(cutting);
    if (problem != null) return setState(() => _error = problem);
    setState(() {
      _busy = true;
      _error = null;
    });
    final api = context.read<ApiClient>();
    String? clean(TextEditingController c) => c.text.trim().isEmpty ? null : c.text.trim();
    try {
      final person = _personId ??
          (_madePerson ??= (await api.addSubscriber(name: _name.text.trim(), phone: _phone.text.trim(), isCompany: _company, kinName: clean(_kin), kinPhone: clean(_kinPhone))).id);
      final piece = cutting ? (_madePiece ??= (await api.cut(land.id, _size!, _unit, clean(_usedFor))).id) : land.id;
      _madeAllocation ??= (await api.allocate(
              subscriberId: person, landId: piece, price: readMoney(_price.text)!, months: _monthly ? int.parse(_months.text.trim()) : 0, firstPayment: _monthly ? readMoney(_first.text) : null,
              realtorId: _realtorId, commissionRate: _commission))
          .id;
      if (_now) await api.confirmAllocation(_madeAllocation!, despiteBalance: true);
      if (!mounted) return;
      say(context, _now ? 'Allotted. The balance is on the record.' : 'Reserved. Record the payments as they come in.');
      context.go('/land?estate=${land.parentId ?? land.id}&plot=$piece');
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final land = _land;
    if (land == null) {
      return Scaffold(body: PageBody(back: 'Back to the map', children: [if (_error == null) const LinearProgressIndicator() else ...[Problem(_error), OutlinedButton(onPressed: _load, child: const Text('Try again'))]]));
    }
    final price = readMoney(_price.text) ?? 0, first = readMoney(_first.text) ?? 0, months = int.tryParse(_months.text.trim()) ?? 0;
    final cutting = !land.isAllotment;
    return Scaffold(
      body: PageBody(back: 'Back to the map', children: [
        Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Text(cutting ? 'Allot from ${landTitle(land)}' : 'Allot ${land.label}', style: Type.h1),
          const SizedBox(height: 4),
          Text(cutting ? 'Enter an exact size. The new boundary is drawn on the open land.' : '${landTitle(land)}, ${sizeOf(land.squareMetres)}'),
        ]),
        if (cutting && _madePiece == null) ...[
          Pair(
            Field('Size', _quantity, key: const Key('quantity'), keyboard: Field.decimal, onChanged: (_) => _preview()),
            Pick('Unit', value: _unit, options: const {AreaUnit.acre: 'Acres', AreaUnit.hectare: 'Hectares', AreaUnit.plot: 'Plots', AreaUnit.squareMetre: 'm²'}, onChanged: (u) {
              _unit = u!;
              _preview();
            }),
          ),
          if (_map case final map? when map.boundary.isNotEmpty)
            SizedBox(
              height: 230,
              child: ClipRRect(
                borderRadius: BorderRadius.circular(8),
                child: EstateMapView(boundary: map.boundary, plots: [for (final p in map.parcels) MapPlot(id: p.id, label: p.label, corners: p.corners)], draft: _cut?.corners ?? const [], label: 'The piece being cut, inside the whole land'),
              ),
            ),
          if (_cut case final c?) Text('${sizeOf(c.squareMetres)}. ${sizeOf(c.open - c.squareMetres)} stays open beside it.', style: Type.bold),
          Problem(_cutError),
          Field('What it will be used for', _usedFor, hint: 'optional, such as oil palm'),
        ],
        Pick<String?>('Subscriber', value: _personId, options: {null: 'New subscriber', for (final p in _people) p.id: '${p.name}, ${p.phone}'}, onChanged: (id) => setState(() => _personId = id)),
        if (_personId == null) ...[
          Choices(value: _company, options: const {false: 'A person', true: 'A company or group'}, onChanged: (v) => setState(() => _company = v)),
          Field(_company ? 'Company or group name' : 'Full name', _name, key: const Key('name'), onChanged: (_) => _madePerson = null),
          Field('Phone', _phone, key: const Key('phone'), keyboard: TextInputType.phone, onChanged: (_) => _madePerson = null),
          if (!_company) Pair(Field('Next of kin', _kin), Field('Their phone', _kinPhone, keyboard: TextInputType.phone)),
        ],
        Field('Agreed price (₦)', _price, key: const Key('price'), keyboard: Field.decimal, onChanged: (_) => setState(() {})),
        Choices(value: _monthly, options: const {false: 'All at once', true: 'In monthly payments'}, onChanged: (v) => setState(() => _monthly = v)),
        if (_monthly) ...[
          Pair(Field('First payment (₦)', _first, key: const Key('first'), keyboard: Field.decimal, onChanged: (_) => setState(() {})),
              Field('Months after that', _months, key: const Key('months'), keyboard: TextInputType.number, onChanged: (_) => setState(() {}))),
          if (months > 0 && price > first) Text('${naira(first)} first, then about ${naira(((price - first) / months).roundToDouble())} each month for $months months.', style: Type.bold),
        ],
        if (_realtors.isNotEmpty)
          Pick<String?>('Realtor who brought the buyer', value: _realtorId, options: {null: 'None, we sold it ourselves', for (final r in _realtors) r.id: '${r.name}, ${r.phone}'}, onChanged: (id) => setState(() {
                _realtorId = id;
                // Their usual rate, to change if another was agreed for this sale.
                if (id != null) _rate.text = plainRate(_realtors.firstWhere((r) => r.id == id).rate ?? _usual);
              })),
        if (_realtorId != null) ...[
          Field('Commission (%)', _rate, key: const Key('commission'), hint: 'of the agreed price', keyboard: Field.decimal, onChanged: (_) => setState(() {})),
          if (price > 0 && _commission != null) Text('Up to ${naira((price * _commission!).round() / 100)} when the land is fully paid for.', style: Type.bold),
        ],
        Labelled('Give it to them now?',
            child: Choices(value: _now, options: const {false: 'Reserve it until it is paid for', true: 'Allot it now'}, onChanged: (v) => setState(() => _now = v))),
        if (_now && price > 0) Notice('${naira(price)} is recorded as still to be paid.', tone: Tone.warn),
        Problem(_error),
        FilledButton(key: const Key('save'), onPressed: _busy ? null : _save, child: Text(_busy ? 'Saving' : _now ? 'Allot this land' : 'Reserve this land')),
      ]),
    );
  }
}
