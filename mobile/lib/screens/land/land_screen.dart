import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';
import 'package:uuid/uuid.dart';

import '../../api/api_client.dart';
import '../../api/land_models.dart';
import '../../api/models.dart';
import '../../state/session.dart';
import '../../survey/area_units.dart';
import '../../survey/field_store.dart';
import '../../survey/survey_draft.dart';
import '../../survey/survey_equipment.dart';
import '../../widgets/survey_widgets.dart';
import 'land_forms.dart';

/// One land, whole or allotted: its size, its allotments and its surveys.
class LandScreen extends StatefulWidget {
  const LandScreen({super.key, required this.landId});
  final String landId;

  @override
  State<LandScreen> createState() => _LandScreenState();
}

class _LandScreenState extends State<LandScreen> {
  LandDetail? _detail;
  SurveyDraft? _draft;
  String? _error;
  bool _offline = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final field = context.read<FieldStore>();
    final api = context.read<ApiClient>();
    final draft = await field.draft(widget.landId);
    Object? json;
    String? error;
    var offline = false;
    try {
      json = await api.landDetailJson(widget.landId);
      await field.cache('land.${widget.landId}', json);
    } on ApiException catch (e) {
      offline = e.isOffline;
      if (offline) json = await field.cached('land.${widget.landId}');
      error = e.message;
    }
    if (!mounted) return;
    setState(() {
      _draft = draft;
      _detail = json == null ? _detail : LandDetail.fromJson(json as Map<String, dynamic>);
      _offline = offline && _detail != null;
      _error = json == null ? error : null;
    });
  }

  Future<void> _go(String path) async {
    await context.push(path);
    if (mounted) await _load();
  }

  Future<void> _capture() async {
    final surveyId = await context.push<String>('/land/${widget.landId}/capture');
    if (surveyId != null && mounted) await context.push('/surveys/$surveyId');
    if (mounted) await _load();
  }

  Future<void> _survey() async {
    final equipment = context.read<SurveyEquipment>();
    final useReceiver = await showModalBottomSheet<bool>(
      context: context,
      useSafeArea: true,
      isScrollControlled: true,
      backgroundColor: Colors.white,
      builder: (context) => Padding(
        padding: const EdgeInsets.fromLTRB(16, 20, 16, 20),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Text('How will you measure?', style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
          const SizedBox(height: 12),
          Card(
            child: ListTile(
              key: const Key('use-receiver'),
              leading: const Icon(Icons.settings_input_antenna),
              title: const Text('RTK receiver'),
              subtitle: Text('Title-grade, to about 2 cm.\n${equipment.isConnected ? '${equipment.link!.name} is connected.' : 'You will connect it next.'}'),
              onTap: () => Navigator.pop(context, true),
            ),
          ),
          const SizedBox(height: 8),
          Card(
            child: ListTile(
              key: const Key('use-phone'),
              leading: const Icon(Icons.smartphone),
              title: const Text('Phone GPS'),
              subtitle: const Text('Indicative only, to about 3 to 5 m. It can\'t be signed for a title.'),
              onTap: () => Navigator.pop(context, false),
            ),
          ),
        ]),
      ),
    );
    if (useReceiver == null || !mounted) return;
    if (useReceiver && !equipment.isConnected) {
      await context.push('/receiver');
      if (!mounted || !equipment.isConnected) return;
    }
    await context.read<FieldStore>().saveDraft(
        widget.landId,
        SurveyDraft(
          id: const Uuid().v4(),
          method: useReceiver ? equipment.method : SurveyMethod.phoneGps,
          receiver: useReceiver ? equipment.link!.name : null,
          antennaHeight: useReceiver ? equipment.antennaHeight : null,
        ));
    if (mounted) await _capture();
  }

  Future<void> _allot() async {
    final api = context.read<ApiClient>();
    try {
      final sizes = await api.plotSizes();
      if (mounted && await addAllotment(context, api, landId: widget.landId, plotSizes: sizes)) await _load();
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  Future<void> _discard() async {
    final sure = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Discard this survey?'),
        content: Text('Its ${_draft!.points.length} measured beacons have not been sent and will be lost.'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text('Keep')),
          TextButton(onPressed: () => Navigator.pop(context, true), child: const Text('Discard')),
        ],
      ),
    );
    if (sure != true || !mounted) return;
    await context.read<FieldStore>().deleteDraft(widget.landId);
    await _load();
  }

  @override
  Widget build(BuildContext context) {
    final canMeasure = context.watch<Session>().workspace?.hasAnyRole(Roles.measuresLand) ?? false;
    final d = _detail;
    final land = d?.land;
    return Scaffold(
      appBar: AppBar(title: Text(land?.reference ?? 'Land')),
      body: CardList(onRefresh: _load, children: [
        if (_offline) const Notice('You are offline. You can still survey, and send it when you are back online.', tone: Tone.warn),
        if (_error != null) Notice(_error!, tone: Tone.bad),
        if (d == null && _error == null) const LinearProgressIndicator(),
        if (land != null) ...[
          if (land.name.isNotEmpty) Text(land.name, style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
          if (land.surveyed != null)
            AreaCard(
                title: land.isAllotment ? 'Surveyed size of this allotment' : 'Surveyed size of the whole land',
                squareMetres: land.surveyed!,
                plotSize: land.plotSize,
                badge: const Tag('Signed', tone: Tone.good))
          else
            Notice(land.isAllotment ? 'This allotment has no signed survey yet.' : 'The whole land has no signed survey yet.'),
          if (land.isAllotment) _allottedCard(land) else if (land.surveyed != null || d!.allotments.isNotEmpty) _balanceCard(d!),
          if (canMeasure && _draft != null)
            Card(
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  Text('Unsent ${_draft!.method.label} survey, ${_draft!.points.length} beacons'),
                  const SizedBox(height: 12),
                  FilledButton(key: const Key('continue'), onPressed: _capture, child: const Text('Continue survey')),
                  TextButton(onPressed: _discard, child: const Text('Discard it')),
                ]),
              ),
            )
          else if (canMeasure)
            FilledButton.icon(
                key: const Key('survey'),
                onPressed: _survey,
                icon: const Icon(Icons.square_foot),
                label: Text(land.isAllotment ? 'Survey this allotment' : 'Survey the whole land')),
          if (!land.isAllotment) ...[
            Row(children: [
              Expanded(child: Text('Allotments', style: Theme.of(context).textTheme.titleMedium)),
              if (canMeasure)
                TextButton.icon(
                    key: const Key('add-allotment'),
                    onPressed: _allot,
                    icon: const Icon(Icons.add),
                    label: const Text('Add')),
            ]),
            if (d!.allotments.isEmpty) const Text('None yet.'),
            for (final a in d.allotments)
              Card(
                child: ListTile(
                  title: Text(a.title, style: const TextStyle(fontWeight: FontWeight.w600)),
                  subtitle: Text('Allotted ${a.allottedText}\n'
                      '${a.surveyed == null ? 'Not surveyed yet' : 'Surveyed ${a.allottedUnit!.format(a.surveyed!, a.plotSize)}'}'),
                  trailing: a.surveyed == null ? const Icon(Icons.chevron_right) : const Tag('Signed', tone: Tone.good),
                  onTap: () => _go('/land/${a.id}'),
                ),
              ),
          ],
          if (d!.surveys.isNotEmpty) Text('Surveys', style: Theme.of(context).textTheme.titleMedium),
          for (final s in d.surveys)
            Card(
              child: ListTile(
                title: Text('${formatNumber(s.squareMetres, 1)} m² ± ${formatNumber(s.uncertainty, s.uncertainty < 10 ? 1 : 0)}'),
                subtitle: Text('${s.method.label} · ${MaterialLocalizations.of(context).formatMediumDate(s.submittedAt.toLocal())}'
                    '${s.capturedBy == null ? '' : ' · ${s.capturedBy}'}'),
                trailing: Column(mainAxisAlignment: MainAxisAlignment.center, crossAxisAlignment: CrossAxisAlignment.end, spacing: 4, children: [
                  Tag.status(s.status),
                  if (s.status == 'Submitted') Tag.grade(s.isTitleGrade),
                ]),
                onTap: () => _go('/surveys/${s.id}'),
              ),
            ),
        ],
      ]),
    );
  }

  Widget _allottedCard(Land land) {
    final gap = land.surveyed == null ? null : land.surveyed! - land.allotted!;
    return FactsCard(title: 'Allotted size', rows: [
      ('Allotted', land.allottedText),
      if (land.allottedUnit != AreaUnit.squareMetre) ('In square metres', '${formatNumber(land.allotted!, 1)} m²'),
      if (gap != null) ('Surveyed against allotted', '${gap >= 0 ? '+' : ''}${formatNumber(gap, 1)} m² (${gap >= 0 ? '+' : ''}${formatNumber(gap / land.allotted! * 100, 1)}%)'),
    ]);
  }

  Widget _balanceCard(LandDetail d) {
    String all(double m2) => [AreaUnit.plot, AreaUnit.acre, AreaUnit.hectare].map((u) => u.format(m2, d.land.plotSize)).join('\n');
    final left = d.remaining;
    return FactsCard(
      title: 'What is allotted',
      rows: [('Allotted', all(d.allotted)), if (left != null) (left < 0 ? 'Over-allotted' : 'Left', all(left.abs()))],
      note: left == null ? 'Survey the whole land to see what is left.' : 'What is left includes roads and open space.',
    );
  }
}
