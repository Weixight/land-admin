import 'dart:async';

import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../api/api_client.dart';
import '../../api/land_models.dart';
import '../../api/map_models.dart';
import '../../format.dart';
import '../../survey/field_store.dart';
import '../../survey/geodesy.dart';
import '../../survey/gnss_fix.dart';
import '../../survey/links/practice_link.dart';
import '../../survey/phone_gps.dart';
import '../../survey/point_averager.dart';
import '../../survey/survey_draft.dart';
import '../../survey/survey_equipment.dart';
import '../../survey/title_grade.dart';
import '../../theme.dart';
import '../../widgets/estate_map.dart';
import '../../widgets/ui.dart';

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
  List<GeoPoint> _known = const [];
  String _title = '';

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
    await _loadKnown();
  }

  /// The land as it is known so far, drawn faintly behind the new corners. Measuring works without it.
  Future<void> _loadKnown() async {
    final field = context.read<FieldStore>(), api = context.read<ApiClient>();
    Future<Map<String, dynamic>?> fetch(String what, Future<Map<String, dynamic>> Function() ask) async {
      try {
        final json = await ask();
        await field.cache(what, json);
        return json;
      } on ApiException {
        return await field.cached(what) as Map<String, dynamic>?;
      }
    }

    final (land, corners) = await (fetch('land.${widget.landId}', () => api.landDetailJson(widget.landId)), fetch('corners.${widget.landId}', () => api.cornersJson(widget.landId))).wait;
    if (!mounted) return;
    setState(() {
      if (land != null) _title = landTitle(LandDetail.fromJson(land).land);
      if (corners != null) _known = LandCorners.fromJson(corners).positions;
    });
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

  Future<void> _stop() async {
    final points = _draft?.points.length ?? 0;
    if (points > 0) {
      final keep = await showDialog<bool>(
        context: context,
        builder: (context) => AlertDialog(
          title: const Text('Stop measuring?', style: Type.h2),
          content: Text('$points ${points == 1 ? 'corner is' : 'corners are'} saved on this phone. You can carry on later.'),
          actions: [
            TextButton(key: const Key('discard'), onPressed: () => Navigator.pop(context, false), child: const Text('Delete them')),
            TextButton(key: const Key('keep'), onPressed: () => Navigator.pop(context, true), child: const Text('Keep for later')),
          ],
        ),
      );
      if (keep == null || !mounted) return;
      if (!keep) {
        if (!await confirm(context, title: 'Delete these corners?', about: 'They have not been sent anywhere, so they can\'t be brought back.', yes: 'Delete')) return;
        if (!mounted) return;
        await context.read<FieldStore>().deleteDraft(widget.landId);
      }
    } else {
      await context.read<FieldStore>().deleteDraft(widget.landId);
    }
    if (mounted) context.pop();
  }

  @override
  Widget build(BuildContext context) {
    final equipment = context.watch<SurveyEquipment>();
    final d = _draft;
    if (d == null) return const Scaffold(body: Center(child: CircularProgressIndicator()));

    final n = d.points.length;
    final a = _averager;
    final figure = n >= 3 ? BoundaryFigure(d.positions) : null;
    final whole = figure != null && !figure.crossesItself;
    final wrong = _wrongEquipment;
    final gap = TitleGrade.misclosure(d);
    final link = equipment.link;
    final fix = _latest == null || _latest!.quality == FixQuality.none ? null : _latest;
    final phone = d.method == SurveyMethod.phoneGps;
    final accuracy = fix?.horizontalAccuracy;
    final good = !phone && fix != null && TitleGrade.problemWith(fix) == null;

    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (popped, _) {
        if (!popped) _stop();
      },
      child: Scaffold(
        body: SafeArea(
          child: Column(children: [
            Expanded(
              child: Stack(fit: StackFit.expand, children: [
                SurveyMap(corners: d.positions, known: _known, closed: whole && gap != null, here: fix?.position, accuracy: accuracy),
                Positioned(
                  left: 12,
                  right: 12,
                  top: 12,
                  child: Row(mainAxisAlignment: MainAxisAlignment.spaceBetween, spacing: 8, children: [
                    OutlinedButton(onPressed: _stop, child: const Text('Stop')),
                    if (_title.isNotEmpty)
                      Flexible(
                        child: Container(
                          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
                          decoration: BoxDecoration(color: Colors.white, borderRadius: BorderRadius.circular(6)),
                          child: Text(_title, overflow: TextOverflow.ellipsis, style: Type.bold),
                        ),
                      ),
                  ]),
                ),
              ]),
            ),
            ConstrainedBox(
              constraints: BoxConstraints(maxHeight: MediaQuery.sizeOf(context).height * 0.6),
              child: SingleChildScrollView(
                padding: const EdgeInsets.fromLTRB(20, 16, 20, 16),
                child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 10, children: [
                  Row(crossAxisAlignment: CrossAxisAlignment.end, children: [
                    Expanded(
                      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                        const Text('Accuracy now', style: Type.mute),
                        Text(accuracy == null ? 'Waiting' : phone ? '${accuracy.toStringAsFixed(accuracy < 10 ? 1 : 0)} m' : '${(accuracy * 100).toStringAsFixed(1)} cm',
                            style: Type.big.copyWith(color: good ? Palette.good : Palette.error)),
                      ]),
                    ),
                    Column(crossAxisAlignment: CrossAxisAlignment.end, children: [
                      const Text('Corners saved', style: Type.mute),
                      Text(_known.length > 2 ? '$n of ${_known.length}' : '$n', style: Type.big),
                    ]),
                  ]),
                  if (d.method == SurveyMethod.practice) const Text('Practice only. These positions are made up.', style: Type.small),
                  if (_gpsError != null) ...[
                    Notice(_gpsError!, tone: Tone.bad),
                    OutlinedButton(onPressed: () => _listen(d), child: const Text('Try again')),
                  ] else if (wrong != null) ...[
                    Notice(wrong, tone: Tone.bad),
                    OutlinedButton(onPressed: () => context.push('/receiver'), child: const Text('Connect the receiver')),
                  ] else if (a != null)
                    ..._measuring(a, n)
                  else ...[
                    Text(_tip(fix, phone, n)),
                    if (figure != null && figure.crossesItself)
                      const Notice('The sides cross. Save the corners in order around the land, and remove the ones out of order.', tone: Tone.bad),
                    if (gap != null) Notice('Corner 1 checked, ${(gap * 100).toStringAsFixed(1)} cm apart.', tone: gap <= TitleGrade.maxMisclosure ? Tone.good : Tone.bad),
                    FilledButton(
                        key: const Key('measure'), style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(60), textStyle: const TextStyle(fontFamily: 'Archivo', fontSize: 18, fontWeight: FontWeight.w600)), onPressed: _measure, child: Text('Save corner ${n + 1}')),
                    if (link is PracticeLink) OutlinedButton(key: const Key('walk-on'), onPressed: link.walkOn, child: const Text('Walk to the next corner (practice)')),
                    if (whole && d.needsClosingCheck && d.closingCheck == null) ...[
                      OutlinedButton(key: const Key('close-check'), onPressed: () => _measure(closing: true), child: const Text('Back at corner 1: close the boundary')),
                      TextButton(key: const Key('review-unchecked'), onPressed: _review, child: const Text('Finish without going back (can\'t be signed)')),
                    ] else if (whole)
                      OutlinedButton(key: const Key('review'), onPressed: _review, child: const Text('Close the boundary')),
                  ],
                  if (a == null && n > 0) TextButton(onPressed: () => _save(d.withoutLastPoint()), child: const Text('Remove the last corner')),
                ]),
              ),
            ),
          ]),
        ),
      ),
    );
  }

  List<Widget> _measuring(PointAverager a, int n) => [
        Text(_closing ? 'Checking corner 1 again. Hold still.' : 'Saving corner ${n + 1}. Hold still.', style: Type.h3),
        ClipRRect(borderRadius: BorderRadius.circular(5), child: LinearProgressIndicator(value: a.progress, minHeight: 10)),
        Text(a.problem ?? '${a.count} of ${a.needed} readings'),
        TextButton(onPressed: () => setState(() => _averager = null), child: const Text('Cancel')),
      ];

  String _tip(GnssFix? fix, bool phone, int n) {
    if (fix == null) return 'Waiting for positions. Stay in the open.';
    if (phone) return 'Phone GPS is only a guide to size. Stand on the corner, then save.';
    return TitleGrade.problemWith(fix) ?? 'Stand the pole upright on the corner, hold it still, then save.';
  }
}
