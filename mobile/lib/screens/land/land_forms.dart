import 'package:material_ui/material_ui.dart';

import '../../api/api_client.dart';
import '../../api/land_models.dart';
import '../../survey/area_units.dart';
import '../../widgets/form_page.dart';

/// A form in a bottom sheet. It stays open with the reason if saving fails, and returns true once saved.
Future<bool> showFormSheet(BuildContext context, {required String title, required String action, required Widget Function(StateSetter) fields, required Future<void> Function() save}) async =>
    await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      backgroundColor: Colors.white,
      builder: (_) => _FormSheet(title: title, action: action, fields: fields, save: save),
    ) ??
    false;

class _FormSheet extends StatefulWidget {
  const _FormSheet({required this.title, required this.action, required this.fields, required this.save});
  final String title, action;
  final Widget Function(StateSetter) fields;
  final Future<void> Function() save;

  @override
  State<_FormSheet> createState() => _FormSheetState();
}

class _FormSheetState extends State<_FormSheet> {
  String? _error;
  bool _busy = false;

  Future<void> _save() async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await widget.save();
      if (mounted) Navigator.pop(context, true);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } on FormatException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => SingleChildScrollView(
        padding: EdgeInsets.fromLTRB(20, 20, 20, 20 + MediaQuery.viewInsetsOf(context).bottom),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Text(widget.title, style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
          const SizedBox(height: 16),
          widget.fields(setState),
          const SizedBox(height: 16),
          ErrorText(_error),
          FilledButton(key: const Key('save'), onPressed: _busy ? null : _save, child: Text(widget.action)),
        ]),
      );
}

/// Reads a number typed with or without thousands separators.
double readNumber(String text, String problem) {
  final v = double.tryParse(text.replaceAll(',', '').trim());
  if (v == null || !v.isFinite || v <= 0) throw FormatException(problem);
  return v;
}

Future<bool> addLand(BuildContext context, ApiClient api) {
  final reference = TextEditingController(), name = TextEditingController();
  return showFormSheet(
    context,
    title: 'Add a whole land',
    action: 'Add land',
    fields: (_) => Column(children: [
      TextField(key: const Key('reference'), controller: reference, decoration: const InputDecoration(labelText: 'Reference', hintText: 'Title or file number')),
      const SizedBox(height: 12),
      TextField(key: const Key('name'), controller: name, decoration: const InputDecoration(labelText: 'Name (optional)')),
    ]),
    save: () => api.addLand(reference.text, name.text),
  );
}

Future<bool> addAllotment(BuildContext context, ApiClient api, {required String landId, required List<PlotSize> plotSizes}) {
  final reference = TextEditingController(), name = TextEditingController(), quantity = TextEditingController(text: '1');
  var unit = AreaUnit.plot;
  var plot = plotSizes.first;
  return showFormSheet(
    context,
    title: 'Add an allotment',
    action: 'Add allotment',
    fields: (setState) {
      final q = double.tryParse(quantity.text.replaceAll(',', ''));
      return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        TextField(key: const Key('reference'), controller: reference, decoration: const InputDecoration(labelText: 'Reference', hintText: 'Such as B-07')),
        const SizedBox(height: 12),
        TextField(key: const Key('name'), controller: name, decoration: const InputDecoration(labelText: 'Allottee or name (optional)')),
        const SizedBox(height: 16),
        const Text('Allot by'),
        const SizedBox(height: 8),
        Wrap(spacing: 8, children: [
          for (final (u, label) in [(AreaUnit.plot, 'Plot'), (AreaUnit.acre, 'Acre'), (AreaUnit.hectare, 'Hectare'), (AreaUnit.squareMetre, 'm²')])
            ChoiceChip(label: Text(label), selected: unit == u, onSelected: (_) => setState(() => unit = u)),
        ]),
        if (unit == AreaUnit.plot && plotSizes.length > 1) ...[
          const SizedBox(height: 16),
          const Text('Plot size'),
          const SizedBox(height: 8),
          Wrap(spacing: 8, children: [
            for (final p in plotSizes) ChoiceChip(label: Text(p.name), selected: p == plot, onSelected: (_) => setState(() => plot = p)),
          ]),
        ],
        const SizedBox(height: 12),
        TextField(
          key: const Key('quantity'),
          controller: quantity,
          keyboardType: const TextInputType.numberWithOptions(decimal: true),
          decoration: InputDecoration(labelText: 'How many ${unit == AreaUnit.squareMetre ? 'square metres' : unit.many}'),
          onChanged: (_) => setState(() {}),
        ),
        const SizedBox(height: 8),
        if (q != null && q > 0 && unit != AreaUnit.squareMetre) Text('That is ${formatNumber(q * unit.squareMetres(plot.squareMetres), 1)} m²${unit == AreaUnit.plot ? ', at ${plot.name} each' : ''}'),
      ]);
    },
    save: () => api.allot(landId, reference.text, name.text, readNumber(quantity.text, 'Enter a size above zero.'), unit, plotSizeId: plot.id),
  );
}
