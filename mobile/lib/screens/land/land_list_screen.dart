import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../api/api_client.dart';
import '../../api/land_models.dart';
import '../../api/models.dart';
import '../../state/session.dart';
import '../../survey/area_units.dart';
import '../../survey/field_store.dart';
import '../../theme.dart';
import '../../widgets/survey_widgets.dart';
import 'land_forms.dart';

/// The whole lands this ministry or estate holds.
class LandListScreen extends StatefulWidget {
  const LandListScreen({super.key});

  @override
  State<LandListScreen> createState() => _LandListScreenState();
}

class _LandListScreenState extends State<LandListScreen> {
  List<Land>? _lands;
  String? _error;
  bool _offline = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final field = context.read<FieldStore>();
    try {
      final json = await context.read<ApiClient>().landJson();
      await field.cache('land', json);
      _show(json);
    } on ApiException catch (e) {
      final saved = e.isOffline ? await field.cached('land') : null;
      if (saved != null) return _show(saved as List, offline: true);
      if (mounted) setState(() => _error = e.message);
    }
  }

  void _show(List<dynamic> json, {bool offline = false}) {
    if (!mounted) return;
    setState(() {
      _lands = [for (final l in json) Land.fromJson(l as Map<String, dynamic>)];
      _offline = offline;
      _error = null;
    });
  }

  Future<void> _plotSize() async {
    final api = context.read<ApiClient>();
    try {
      final current = await api.plotSize();
      if (mounted) await editPlotSize(context, api, current);
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  @override
  Widget build(BuildContext context) {
    final workspace = context.watch<Session>().workspace;
    final lands = _lands;
    return Scaffold(
      appBar: AppBar(title: const Text('Land and surveys'), actions: [
        if (workspace?.hasRole(Roles.administrator) ?? false)
          IconButton(tooltip: 'Size of one plot', icon: const Icon(Icons.straighten), onPressed: _plotSize),
        IconButton(tooltip: 'Survey receiver', icon: const Icon(Icons.settings_input_antenna), onPressed: () => context.push('/receiver')),
      ]),
      floatingActionButton: (workspace?.hasAnyRole(Roles.measuresLand) ?? false)
          ? FloatingActionButton.extended(
              key: const Key('add-land'),
              icon: const Icon(Icons.add),
              label: const Text('Add land'),
              onPressed: () async {
                if (await addLand(context, context.read<ApiClient>())) await _load();
              })
          : null,
      body: CardList(onRefresh: _load, children: [
        if (_offline) const Notice('You are offline. This is the last list this phone saw.', tone: Tone.warn),
        if (_error != null) Notice(_error!, tone: Tone.bad),
        if (lands == null && _error == null) const LinearProgressIndicator(),
        if (lands != null && lands.isEmpty) const Text('No land yet. Add the entire parcel first, then survey it and split it into allotments.'),
        for (final l in lands ?? const <Land>[])
          Card(
            child: ListTile(
              title: Text(l.title, style: const TextStyle(fontWeight: FontWeight.w600)),
              subtitle: Text([
                l.surveyed == null
                    ? 'Not surveyed yet'
                    : '${AreaUnit.hectare.format(l.surveyed!, l.plotSize)} · ${AreaUnit.plot.format(l.surveyed!, l.plotSize)}',
                '${l.allotmentCount} ${l.allotmentCount == 1 ? 'allotment' : 'allotments'}',
              ].join('\n')),
              leading: Icon(l.surveyed == null ? Icons.crop_free : Icons.verified_outlined, color: l.surveyed == null ? Palette.muted : Theme.of(context).colorScheme.primary),
              trailing: const Icon(Icons.chevron_right),
              onTap: () async {
                await context.push('/land/${l.id}');
                if (mounted) await _load();
              },
            ),
          ),
      ]),
    );
  }
}
