import 'dart:async';

import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../survey/area_units.dart';
import '../../survey/field_store.dart';
import '../../survey/geodesy.dart';
import '../../survey/gnss_fix.dart';
import '../../survey/links/practice_link.dart';
import '../../survey/phone_gps.dart';
import '../../survey/point_averager.dart';
import '../../survey/survey_draft.dart';
import '../../survey/survey_equipment.dart';
import '../../survey/title_grade.dart';
import '../../widgets/survey_widgets.dart';

/// Walk the boundary and measure each corner beacon in order. Every beacon is saved on the phone at once.
class CaptureScreen extends StatefulWidget {
  const CaptureScreen({super.key, required this.landId});
  final String landId;

  @override
  State<CaptureScreen> createState() => _CaptureScreenState();
}

class _CaptureScreenState extends State<CaptureScreen> {
  SurveyDraft? _draft;
  StreamSubscription<GnssFix>? _fixes;
  GnssFix? _latest;
  Timer? _stale;
  PointAverager? _averager;
  bool _closing = false;
  String? _gpsError;

  @override
  void initState() {
    super.initState();
    _open();
  }

  Future<void> _open() async {
    final draft = await context.read<FieldStore>().draft(widget.landId);
    if (!mounted) return;
    if (draft == null) return context.pop();
    setState(() => _draft = draft);
    _listen(draft);
  }

  void _listen(SurveyDraft draft) {
    final source = draft.method == SurveyMethod.phoneGps ? context.read<PhoneGps>().fixes() : context.read<SurveyEquipment>().fixes;
    _fixes?.cancel();
    setState(() => _gpsError = null);
    _fixes = source.listen(_onFix, onError: (Object e) {
      if (mounted) setState(() => _gpsError = '$e');
    });
  }

  @override
  void dispose() {
    _fixes?.cancel();
    _stale?.cancel();
    super.dispose();
  }

  void _onFix(GnssFix fix) {
    if (!mounted) return;
    _stale?.cancel();
    _stale = Timer(SurveyEquipment.staleAfter * 2, () {
      if (mounted) setState(() => _latest = null);
    });
    final a = _averager;
    setState(() {
      _latest = fix;
      if (a != null && _wrongEquipment == null) a.add(fix);
    });
    if (a != null && a.isDone) _finishBeacon(a);
  }

  /// A draft begun with one kind of receiver can't be carried on with another: its grade would be wrong.
  String? get _wrongEquipment {
    final d = _draft;
    if (d == null || d.method == SurveyMethod.phoneGps) return null;
    final e = context.read<SurveyEquipment>();
    if (!e.isConnected) return 'The receiver is not connected.';
    return e.method == d.method ? null : 'This survey was begun with the ${d.method.label}.';
  }

  Future<void> _finishBeacon(PointAverager a) async {
    _averager = null;
    final equipment = context.read<SurveyEquipment>();
    var draft = _draft!;
    final point = a.toPoint(_closing ? draft.points.first.label : 'B${draft.points.length + 1}');
    if (draft.method != SurveyMethod.phoneGps) draft = draft.withCorrectionSource(equipment.correctionSource);
    draft = _closing ? draft.withClosingCheck(point) : draft.withPoint(point);
    final closed = _closing;
    _closing = false;
    await _save(draft);
    if (closed && mounted) _review();
  }

  Future<void> _save(SurveyDraft draft) async {
    setState(() => _draft = draft);
    await context.read<FieldStore>().saveDraft(widget.landId, draft);
  }

  void _measure({bool closing = false}) => setState(() {
        _closing = closing;
        _averager = PointAverager(_draft!.method, antennaHeight: _draft!.antennaHeight);
      });

  /// Leaves with the stored survey's id once it is sent; otherwise measuring carries on here.
  Future<void> _review() async {
    final surveyId = await context.push<String>('/land/${widget.landId}/review');
    if (surveyId != null && mounted) context.pop(surveyId);
  }

  @override
  Widget build(BuildContext context) {
    final equipment = context.watch<SurveyEquipment>();
    final d = _draft;
    if (d == null) return const Scaffold(body: Center(child: CircularProgressIndicator()));

    final n = d.points.length;
    final a = _averager;
    final figure = n >= 3 ? BoundaryFigure(d.positions) : null;
    final wrong = _wrongEquipment;
    final gap = TitleGrade.misclosure(d);
    final link = equipment.link;

    return Scaffold(
      appBar: AppBar(title: Text('Measure with ${d.method.label}')),
      body: CardList(children: [
        BoundarySketch(
          corners: d.positions,
          labels: [for (final p in d.points) p.label],
          closed: n >= 3,
          here: _latest == null || _latest!.quality == FixQuality.none ? null : _latest!.position,
          hereAccuracy: _latest?.horizontalAccuracy,
        ),
        if (_gpsError != null) ...[
          Notice(_gpsError!, tone: Tone.bad),
          OutlinedButton(onPressed: () => _listen(d), child: const Text('Try again')),
        ],
        if (wrong != null) ...[
          Notice(wrong, tone: Tone.bad),
          OutlinedButton(onPressed: () => context.push('/receiver'), child: const Text('Connect the receiver')),
        ] else if (_gpsError == null)
          _status(d),
        if (d.method == SurveyMethod.practice) const Notice('Practice only. These positions are made up.', tone: Tone.warn),
        if (figure != null)
          Text('So far: ${formatNumber(figure.squareMetres, 1)} m², ${figure.perimeter.toStringAsFixed(1)} m around', style: Theme.of(context).textTheme.titleMedium),
        if (figure != null && figure.crossesItself) const Notice('The sides cross. Measure the beacons in order around the land, and undo the ones out of order.', tone: Tone.bad),
        if (a != null)
          Card(
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                Text(_closing ? 'Checking ${d.points.first.label} again' : 'Measuring beacon B${n + 1}. Hold still.', style: Theme.of(context).textTheme.titleMedium),
                const SizedBox(height: 12),
                LinearProgressIndicator(value: a.progress),
                const SizedBox(height: 8),
                Text(a.problem ?? '${a.count} of ${a.needed} readings'),
                TextButton(onPressed: () => setState(() => _averager = null), child: const Text('Cancel')),
              ]),
            ),
          )
        else ...[
          if (wrong == null)
            FilledButton.icon(
                key: const Key('measure'), onPressed: _gpsError == null ? _measure : null, icon: const Icon(Icons.add_location_alt_outlined), label: Text('Measure beacon B${n + 1}')),
          if (link is PracticeLink) OutlinedButton(key: const Key('walk-on'), onPressed: link.walkOn, child: const Text('Walk to the next beacon')),
          if (figure != null && !figure.crossesItself && d.needsClosingCheck && d.closingCheck == null) ...[
            Text('When every beacon is in, go back to ${d.points.first.label} and measure it once more. This proves the survey holds together.'),
            if (wrong == null)
              OutlinedButton.icon(
                  key: const Key('close-check'), onPressed: () => _measure(closing: true), icon: const Icon(Icons.fact_check_outlined), label: Text('All beacons in: check ${d.points.first.label} again')),
          ],
          if (gap != null) Notice('${d.points.first.label} checked, ${(gap * 100).toStringAsFixed(1)} cm apart.', tone: gap <= TitleGrade.maxMisclosure ? Tone.good : Tone.bad),
          if (figure != null && !figure.crossesItself)
            d.needsClosingCheck && d.closingCheck == null
                ? TextButton(key: const Key('review-unchecked'), onPressed: _review, child: const Text('Finish without the check (not title-grade)'))
                : OutlinedButton(key: const Key('review'), onPressed: _review, child: const Text('Finish and review')),
          if (n > 0) TextButton.icon(onPressed: () => _save(d.withoutLastPoint()), icon: const Icon(Icons.undo), label: Text('Undo ${d.points.last.label}')),
        ],
      ]),
    );
  }

  Widget _status(SurveyDraft d) {
    final fix = _latest;
    if (fix == null) return const Notice('Waiting for positions.', tone: Tone.warn);
    final accuracy = fix.horizontalAccuracy;
    if (d.method == SurveyMethod.phoneGps) {
      return Notice('Phone GPS, accurate to about ${accuracy == null ? '?' : accuracy.toStringAsFixed(0)} m. Stand on the beacon.');
    }
    final problem = TitleGrade.problemWith(fix);
    return problem != null
        ? Notice(problem, tone: Tone.warn)
        : Notice('RTK fixed, ${(accuracy! * 100).toStringAsFixed(1)} cm, ${fix.satellites} satellites. Hold the pole level on the beacon.', tone: Tone.good);
  }
}
