import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../api/api_client.dart';
import '../../survey/area_units.dart';
import '../../survey/field_store.dart';
import '../../survey/geodesy.dart';
import '../../survey/survey_draft.dart';
import '../../survey/title_grade.dart';
import '../../widgets/survey_widgets.dart';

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
      _plotSize = ((land?['land'] as Map<String, dynamic>?)?['plotSquareMetres'] as num?)?.toDouble() ?? _plotSize;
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
    final labels = [for (final p in d.points) p.label];
    final figure = BoundaryFigure(d.positions);
    final gap = TitleGrade.misclosure(d);
    final isTitleGrade = d.method == SurveyMethod.rtkReceiver && gap != null && gap <= TitleGrade.maxMisclosure;
    return Scaffold(
      appBar: AppBar(title: const Text('Review survey')),
      body: CardList(children: [
        BoundarySketch(corners: d.positions, labels: labels),
        AreaCard(
            title: 'Measured size',
            squareMetres: figure.squareMetres,
            plotSize: _plotSize,
            uncertainty: figure.areaUncertainty([for (final p in d.points) p.horizontalAccuracy]),
            badge: Tag.grade(isTitleGrade)),
        if (!isTitleGrade)
          Notice(
              switch (d.method) {
                SurveyMethod.phoneGps => 'Phone GPS is only a guide to size. Use an RTK receiver for a title.',
                SurveyMethod.practice => 'A practice survey, not real positions.',
                SurveyMethod.rtkReceiver => gap == null
                    ? 'The first beacon was not checked again, so this can\'t be signed.'
                    : 'The closing check missed by ${(gap * 100).toStringAsFixed(1)} cm. The limit is 5 cm, so this can\'t be signed.',
              },
              tone: Tone.warn),
        SidesTable(SidesTable.rowsOf(figure, labels)),
        FactsCard(title: 'Checks', rows: [
          ('Distance around', '${figure.perimeter.toStringAsFixed(2)} m'),
          ('Beacons', '${d.points.length}'),
          if (gap != null) ('Closing check', '${(gap * 100).toStringAsFixed(1)} cm'),
          if (d.correctionSource != null) ('Corrections', d.correctionSource!),
        ]),
        if (_error != null) Notice(_error!, tone: Tone.bad),
        FilledButton(key: const Key('send'), onPressed: _busy ? null : _send, child: Text(_busy ? 'Sending' : 'Send survey')),
        TextButton(onPressed: _busy ? null : () => context.pop(), child: const Text('Back to measuring')),
      ]),
    );
  }
}
