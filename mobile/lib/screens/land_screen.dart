import 'dart:async';

import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../api/land_models.dart';
import '../api/map_models.dart';
import '../api/models.dart';
import '../api/plot_state.dart';
import '../api/sales_models.dart';
import '../format.dart';
import '../state/session.dart';
import '../survey/field_store.dart';
import '../theme.dart';
import '../widgets/estate_map.dart';
import '../widgets/ui.dart';
import 'survey/survey_flow.dart';

/// The estate's land as a map, with what can be done on the plot that is chosen.
class LandScreen extends StatefulWidget {
  const LandScreen({super.key, this.estateId, this.plotId});

  /// What to open on, when another page points here.
  final String? estateId, plotId;

  @override
  State<LandScreen> createState() => _LandScreenState();
}

class _LandScreenState extends State<LandScreen> {
  List<Land>? _estates;
  String? _estateId, _plotId;
  LandDetail? _detail;
  EstateMap? _map;
  List<MapPlot> _plots = const [];
  SalesSummary? _summary;
  Allocation? _held;
  Set<String> _drafts = const {};
  PlotState? _only;
  bool _near = false, _offline = false;
  String? _error;

  /// The button of the estate on the map, to bring it into view in a long row.
  final _shown = GlobalKey();

  @override
  void initState() {
    super.initState();
    _estateId = widget.estateId;
    _plotId = widget.plotId;
    _near = widget.plotId != null;
    _load();
  }

  @override
  void didUpdateWidget(LandScreen old) {
    super.didUpdateWidget(old);
    if (widget.estateId == null || (widget.estateId == old.estateId && widget.plotId == old.plotId)) return;
    if (widget.estateId != _estateId) _clear();
    _estateId = widget.estateId;
    _plotId = widget.plotId;
    _near = widget.plotId != null;
    _load();
  }

  void _clear() {
    _detail = null;
    _map = null;
    _plots = const [];
    _summary = null;
    _held = null;
    _only = null;
  }

  Workspace? get _workspace => context.read<Session>().workspace;
  bool get _seesSales => _workspace?.hasAnyRole(Roles.seesSales) ?? false;

  /// From the service, or the copy this phone keeps when there is no network.
  Future<Object?> _fetch(String what, Future<Object> Function() ask) async {
    final field = context.read<FieldStore>();
    try {
      final json = await ask();
      await field.cache(what, json);
      return json;
    } on ApiException catch (e) {
      final saved = e.isOffline ? await field.cached(what) : null;
      if (saved == null) rethrow;
      _offline = true;
      return saved;
    }
  }

  Future<void> _load() async {
    final api = context.read<ApiClient>();
    final field = context.read<FieldStore>();
    _offline = false;
    try {
      final estates = [for (final l in await _fetch('land', api.landJson) as List) Land.fromJson(l as Map<String, dynamic>)];
      final id = estates.any((l) => l.id == _estateId) ? _estateId : (estates.isEmpty ? null : estates.reduce((a, b) => b.allotmentCount > a.allotmentCount ? b : a).id);
      if (!mounted) return;
      setState(() {
        _estates = estates;
        _estateId = id;
        _error = null;
      });
      if (id == null) return;
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (_shown.currentContext case final chip?) Scrollable.ensureVisible(chip, alignment: 0.5, duration: const Duration(milliseconds: 200));
      });
      final (detail, map) = await (_fetch('land.$id', () => api.landDetailJson(id)), _fetch('map.$id', () => api.mapJson(id))).wait;
      if (!mounted || id != _estateId) return;
      final d = LandDetail.fromJson(detail as Map<String, dynamic>), m = EstateMap.fromJson(map as Map<String, dynamic>);
      final known = {for (final a in d.allotments) a.id: a};
      final drafts = <String>{for (final l in [d.land, ...d.allotments.where((a) => a.id == _plotId)]) if ((await field.draft(l.id))?.points.isNotEmpty ?? false) l.id};
      if (!mounted || id != _estateId) return;
      setState(() {
        _detail = d;
        _map = m;
        _plots = [for (final p in m.parcels) MapPlot(id: p.id, label: p.label, corners: p.corners, name: known[p.id]?.name ?? '', state: known[p.id]?.state ?? PlotState.held)];
        _drafts = drafts;
        if (!known.containsKey(_plotId)) _plotId = null;
      });
      await _loadHeld();
      if (_seesSales && !_offline) {
        final summary = await api.salesSummary(id);
        if (mounted && id == _estateId) setState(() => _summary = summary);
      }
    } on ParallelWaitError<Object?, (AsyncError?, AsyncError?)> catch (e) {
      final cause = (e.errors.$1 ?? e.errors.$2)!.error;
      if (cause is! ApiException) rethrow;
      if (mounted) setState(() => _error = cause.message);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Land? get _plot => _detail?.allotments.where((a) => a.id == _plotId).firstOrNull;

  Future<void> _loadHeld() async {
    final id = _plot?.allocationId;
    if (id == null || !_seesSales) return;
    try {
      final (held, _) = await context.read<ApiClient>().allocation(id);
      if (mounted && _plot?.allocationId == id) setState(() => _held = held);
    } on ApiException {
      // The panel still shows who holds it.
    }
  }

  Future<void> _choose(String? id) async {
    setState(() {
      _plotId = id == _plotId ? null : id;
      _near = _plotId != null;
      _held = null;
    });
    final chosen = _plotId;
    if (chosen == null) return;
    final draft = await context.read<FieldStore>().draft(chosen);
    if (!mounted) return;
    if (draft?.points.isNotEmpty ?? false) setState(() => _drafts = {..._drafts, chosen});
    await _loadHeld();
  }

  void _switch(String id) {
    setState(() {
      _clear();
      _estateId = id;
      _plotId = null;
      _near = false;
    });
    _load();
  }

  Future<void> _open(String path) async {
    await context.push(path);
    if (mounted) await _load();
  }

  Future<void> _measure(Land land) async {
    await measureLand(context, landId: land.id, title: landTitle(land));
    if (mounted) await _load();
  }

  @override
  Widget build(BuildContext context) {
    context.watch<Session>();
    final estates = _estates, plot = _plot, land = _detail?.land;
    final canMeasure = _workspace?.hasAnyRole(Roles.measuresLand) ?? false;
    return Scaffold(
      // The ground of the map, so that it shows behind the round corners below it.
      backgroundColor: Palette.ground,
      body: SafeArea(
        bottom: false,
        child: Column(children: [
          Expanded(
            flex: 11,
            child: Stack(fit: StackFit.expand, children: [
              if (_map != null)
                EstateMapView(
                  boundary: _map!.boundary,
                  plots: _plots,
                  selected: {?_plotId},
                  only: plot == null ? _only : null,
                  near: _near,
                  onTap: _choose,
                  label: 'Map of ${land == null ? 'the land' : landTitle(land)}',
                )
              else
                const ColoredBox(color: Palette.ground),
              Positioned(
                left: 12,
                right: 8,
                top: 12,
                child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Expanded(
                    child: SingleChildScrollView(
                      scrollDirection: Axis.horizontal,
                      child: Row(spacing: 6, children: [
                        for (final l in estates ?? const <Land>[])
                          Semantics(
                            key: l.id == _estateId ? _shown : null,
                            selected: l.id == _estateId,
                            child: OutlinedButton(
                              onPressed: () => _switch(l.id),
                              style: OutlinedButton.styleFrom(
                                  minimumSize: const Size(44, 44),
                                  backgroundColor: l.id == _estateId ? Palette.plum : Colors.white,
                                  foregroundColor: l.id == _estateId ? Colors.white : Palette.plum,
                                  shape: const StadiumBorder(),
                                  textStyle: const TextStyle(fontFamily: 'Archivo', fontSize: 15, fontWeight: FontWeight.w600)),
                              child: Text(landTitle(l)),
                            ),
                          ),
                      ]),
                    ),
                  ),
                  const SizedBox(width: 6),
                  IconButton(
                    key: const Key('account'),
                    tooltip: 'Account',
                    onPressed: () => context.go('/more/account'),
                    icon: const Icon(Icons.person_outline, color: Colors.white),
                    style: IconButton.styleFrom(backgroundColor: Palette.plum, minimumSize: const Size(44, 44)),
                  ),
                ]),
              ),
            ]),
          ),
          Expanded(
            flex: 9,
            child: Material(
              color: Colors.white,
              borderRadius: const BorderRadius.vertical(top: Radius.circular(20)),
              clipBehavior: Clip.antiAlias,
              child: RefreshIndicator(
              onRefresh: _load,
              child: ListView(
                physics: const AlwaysScrollableScrollPhysics(),
                padding: const EdgeInsets.fromLTRB(20, 16, 20, 20),
                children: _spaced([
                  if (_offline) const Notice('No network. This is what this phone last saw. You can still measure.', tone: Tone.warn),
                  if (_error != null) ...[Problem(_error), OutlinedButton(onPressed: _load, child: const Text('Try again'))],
                  if (_error == null && (estates == null || (_estateId != null && _detail == null))) const LinearProgressIndicator(),
                  if (estates != null && estates.isEmpty) ..._empty(canMeasure),
                  if (land != null) ...(plot == null ? _whole(land, canMeasure) : _one(plot, canMeasure)),
                ]),
              ),
            ),
            ),
          ),
        ]),
      ),
    );
  }

  static List<Widget> _spaced(List<Widget> items) => [for (final (i, w) in items.indexed) Padding(padding: EdgeInsets.only(top: i == 0 ? 0 : 12), child: w)];

  List<Widget> _empty(bool canMeasure) => [
        const Text('No land yet', style: Type.h2),
        const Text('Photograph the survey plan of your land to begin. Its boundary becomes the map.'),
        if (canMeasure) FilledButton(key: const Key('first-plan'), onPressed: () => _open('/plans/new'), child: const Text('Photograph a paper plan')),
      ];

  List<Widget> _whole(Land land, bool canMeasure) {
    final loose = _detail!.allotments.where((a) => _plots.every((p) => p.id != a.id)).toList();
    final counts = {for (final s in PlotState.values) s: _detail!.allotments.where((a) => a.state == s).length};
    final shown = [for (final s in PlotState.values) if (counts[s]! > 0) s];
    final canCut = _map!.boundary.isNotEmpty && (_workspace?.hasAnyRole(Roles.sells) ?? false);
    return [
      Wrap(alignment: WrapAlignment.spaceBetween, crossAxisAlignment: WrapCrossAlignment.end, spacing: 12, children: [
        Text(landTitle(land), style: Type.h2),
        if (land.squareMetres > 0) Text(sizeOf(land.squareMetres), style: Type.bold),
      ]),
      if (_map!.boundary.isEmpty) ...[
        const Notice('This land has no digital boundary yet.'),
        if (canMeasure) FilledButton(onPressed: () => _open('/plans/new?land=${land.id}'), child: const Text('Photograph its paper plan')),
      ],
      if (shown.isNotEmpty)
        LayoutBuilder(
          builder: (_, box) => Wrap(spacing: 8, runSpacing: 8, children: [
            for (final s in shown)
              SizedBox(
                width: (box.maxWidth - 8) / 2,
                child: Semantics(
                  selected: _only == s,
                  child: OutlinedButton(
                    onPressed: () => setState(() => _only = _only == s ? null : s),
                    style: OutlinedButton.styleFrom(
                        backgroundColor: _only == s ? Palette.plumSoft : Colors.white,
                        foregroundColor: Palette.ink,
                        side: BorderSide(color: _only == s ? Palette.plum : const Color(0xFFB5AAB9)),
                        padding: const EdgeInsets.symmetric(horizontal: 12),
                        textStyle: const TextStyle(fontFamily: 'Archivo', fontSize: 15, fontWeight: FontWeight.w500)),
                    child: Row(spacing: 8, children: [StateDot(s), Expanded(child: Text(s.label)), Text('${counts[s]}', style: Type.bold)]),
                  ),
                ),
              ),
          ]),
        ),
      if (_summary case final s?) Column(children: [Fact('Received', shortNaira(s.paid)), Fact('Still to be paid', shortNaira(s.balance)), if (s.overdue > 0) Fact('Overdue now', shortNaira(s.overdue))]),
      if (_plots.isNotEmpty) const Text('Tap a plot to open it.', style: Type.small),
      if (canCut) OutlinedButton(key: const Key('cut'), onPressed: () => _open('/land/${land.id}/allot'), child: const Text('Allot open land by the acre')),
      if (canMeasure) OutlinedButton(key: const Key('measure-whole'), onPressed: () => _measure(land), child: Text(_drafts.contains(land.id) ? 'Carry on measuring' : 'Measure the whole land')),
      if (loose.isNotEmpty) ...[
        const Text('Not on the map yet', style: Type.h3),
        for (final a in loose) OpenRow(title: a.name.isEmpty ? a.reference : '${a.reference}, ${a.name}', about: '${sizeOf(a.squareMetres)}, ${a.state.label.toLowerCase()}', onTap: () => _choose(a.id)),
      ],
    ];
  }

  List<Widget> _one(Land plot, bool canMeasure) {
    // Not the last plot's, while this one's is still on its way.
    final held = _held?.id == plot.allocationId ? _held : null;
    final sells = _workspace?.hasAnyRole(Roles.sells) ?? false;
    return [
      Row(children: [
        Expanded(child: Text(plot.label, style: Type.h1)),
        StateLabel(plot.state),
        IconButton(tooltip: 'Close', onPressed: () => _choose(null), icon: const Icon(Icons.close)),
      ]),
      Row(spacing: 12, children: [
        if (held?.subscriberName ?? plot.subscriberName case final name?) Avatar(name, size: 44),
        Expanded(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            if (held != null || plot.subscriberName != null) Text(held?.subscriberName ?? plot.subscriberName!, style: Type.bold),
            Text([if (held != null) held.subscriberPhone, sizeOf(plot.squareMetres), if (plot.name.isNotEmpty) plot.name].join(', '), style: Type.mute),
          ]),
        ),
      ]),
      if (held != null) PaidBar(held.share, paid: naira(held.paid), left: naira(held.balance < 0 ? 0 : held.balance)),
      if (sells && plot.availability == 'Available') FilledButton(key: const Key('allot'), onPressed: () => _open('/land/${plot.id}/allot'), child: const Text('Allot this land')),
      if (sells && held != null && held.balance > 0) FilledButton(key: const Key('pay'), onPressed: () => _open('/record-payment?allocation=${held.id}'), child: const Text('Record payment')),
      Row(spacing: 8, children: [
        if (canMeasure) Expanded(child: OutlinedButton(key: const Key('measure-plot'), onPressed: () => _measure(plot), child: Text(_drafts.contains(plot.id) ? 'Carry on measuring' : 'Measure it', textAlign: TextAlign.center))),
        Expanded(child: OutlinedButton(key: const Key('corners'), onPressed: () => _open('/land/${plot.id}/corners'), child: const Text('Find its corners', textAlign: TextAlign.center))),
      ]),
      Fact('Boundary', plot.surveyed != null ? 'Signed survey' : plot.planned != null ? 'From a paper plan' : _plots.any((p) => p.id == plot.id) ? 'From the layout' : 'None yet'),
      if (plot.signedSurveyId != null) TextButton(onPressed: () => _open('/surveys/${plot.signedSurveyId}'), child: const Text('See the survey')),
      if (held != null && held.parcels.length > 1) Text('Held together with ${held.parcels.length - 1} more, as ${parcelNames(held.parcels)}.', style: Type.small),
      if (held != null) TextButton(onPressed: () => _open('/subscribers/${held.subscriberId}'), child: Text('Open ${held.subscriberName}')),
    ];
  }
}
