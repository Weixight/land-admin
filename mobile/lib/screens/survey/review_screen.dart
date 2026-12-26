import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../api/api_client.dart';
import '../../api/land_models.dart';
import '../../format.dart';
import '../../survey/area_units.dart';
import '../../survey/field_store.dart';
import '../../survey/geodesy.dart';
import '../../survey/survey_draft.dart';
import '../../survey/title_grade.dart';
import '../../theme.dart';
import '../../widgets/estate_map.dart';
import '../../widgets/survey_facts.dart';
import '../../widgets/ui.dart';

/// The measured boundary before it is sent.
class ReviewScreen extends StatefulWidget {
  const ReviewScreen({super.key, required this.landId});
  final String landId;

  @override
  State<ReviewScreen> createState() => _ReviewScreenState();
}

class _ReviewScreenState extends State<ReviewScreen> {
  SurveyDraft? _draft;
  double _plotSize = AreaUnit.defaultPlot;
  String _title = '';
  String? _error;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _open();
  }

  Future<void> _open() async {
    final field = context.read<FieldStore>();
    final draft = await field.draft(widget.landId);
    final land = await field.cached('land.${widget.landId}') as Map<String, dynamic>?;
    if (!mounted) return;
    if (draft == null || draft.points.length < 3) return context.pop();
    setState(() {
      _draft = draft;
      if (land != null) {
        final l = LandDetail.fromJson(land).land;
        _plotSize = l.plotSize;
        _title = landTitle(l);
      }
    });
  }

  Future<void> _send() async {
    final field = context.read<FieldStore>();
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final survey = await context.read<ApiClient>().submitSurvey(widget.landId, _draft!);
      await field.deleteDraft(widget.landId);
      if (mounted) context.pop(survey.id);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.isOffline ? 'No connection. The survey is safe on this phone: send it when you are back online.' : e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final d = _draft;
    if (d == null) return const Scaffold(body: Center(child: CircularProgressIndicator()));
    final figure = BoundaryFigure(d.positions);
    final gap = TitleGrade.misclosure(d);
    final isTitleGrade = d.method == SurveyMethod.rtkReceiver && gap != null && gap <= TitleGrade.maxMisclosure;
    return Scaffold(
      body: SafeArea(
        bottom: false,
        child: Column(children: [
          SizedBox(height: (MediaQuery.sizeOf(context).height * 0.32).clamp(180, 320), child: SurveyMap(corners: d.positions, closed: true, showSides: true)),
          Expanded(
            child: PageBody(
              back: 'Back to measuring',
              bottom: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 10, children: [
                Text(
                    isTitleGrade
                        ? 'Ready for the surveyor to check and sign.'
                        : switch (d.method) {
                            SurveyMethod.phoneGps => 'Sketch only. It can\'t be signed as a title survey.',
                            SurveyMethod.practice => 'A practice survey, not real positions.',
                            SurveyMethod.rtkReceiver => gap == null
                                ? 'Corner 1 was not checked again, so this can\'t be signed.'
                                : 'The closing check missed by ${(gap * 100).toStringAsFixed(1)} cm. The limit is 5 cm, so this can\'t be signed.',
                          },
                    style: TextStyle(fontWeight: FontWeight.w600, color: isTitleGrade ? Palette.good : Palette.error)),
                Problem(_error),
                FilledButton(key: const Key('send'), onPressed: _busy ? null : _send, child: Text(_busy ? 'Sending' : isTitleGrade ? 'Send to the surveyor' : 'Save as a sketch')),
              ]),
              children: [
                MeasuredSize(
                    title: _title, squareMetres: figure.squareMetres, plotSize: _plotSize, uncertainty: figure.areaUncertainty([for (final p in d.points) p.horizontalAccuracy])),
                Facts([
                  ('Perimeter', '${figure.perimeter.toStringAsFixed(2)} m'),
                  ('Closing check', gap == null ? 'Not done' : '${(gap * 100).toStringAsFixed(1)} cm, ${gap <= TitleGrade.maxMisclosure ? 'good' : 'too wide'}'),
                  ('Measured with', d.receiver ?? d.method.label),
                  if (d.correctionSource != null) ('Corrections', d.correctionSource!),
                ]),
                SidesTable(SidesTable.rowsOf(figure, [for (var i = 1; i <= d.points.length; i++) '$i'])),
              ],
            ),
          ),
        ]),
      ),
    );
  }
}
