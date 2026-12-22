import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../api/api_client.dart';
import '../../api/land_models.dart';
import '../../api/models.dart';
import '../../state/session.dart';
import '../../survey/area_units.dart';
import '../../widgets/survey_widgets.dart';
import 'land_forms.dart';

/// A stored survey with the server's figures, and the survey officer's decision on it.
class SurveyScreen extends StatefulWidget {
  const SurveyScreen({super.key, required this.surveyId});
  final String surveyId;

  @override
  State<SurveyScreen> createState() => _SurveyScreenState();
}

class _SurveyScreenState extends State<SurveyScreen> {
  Survey? _survey;
  double _plotSize = AreaUnit.defaultPlot;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final api = context.read<ApiClient>();
    try {
      final survey = await api.survey(widget.surveyId);
      final land = LandDetail.fromJson(await api.landDetailJson(survey.landId)).land;
      if (!mounted) return;
      setState(() {
        _survey = survey;
        _plotSize = land.plotSize;
        _error = null;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _sign() async {
    final api = context.read<ApiClient>();
    final name = TextEditingController(text: context.read<Session>().auth?.user.fullName), licence = TextEditingController();
    var confirmed = false;
    final done = await showFormSheet(context,
        title: 'Sign this survey',
        action: 'Sign survey',
        fields: (setState) => Column(children: [
              const Text('Signing sets the official boundary of this land. Your name and licence number are kept in the activity log.'),
              const SizedBox(height: 16),
              TextField(key: const Key('surveyor-name'), controller: name, decoration: const InputDecoration(labelText: 'Surveyor\'s full name')),
              const SizedBox(height: 12),
              TextField(key: const Key('licence'), controller: licence, decoration: const InputDecoration(labelText: 'Licence number')),
              CheckboxListTile(
                  key: const Key('confirm-beacons'),
                  contentPadding: EdgeInsets.zero,
                  controlAffinity: ListTileControlAffinity.leading,
                  value: confirmed,
                  onChanged: (v) => setState(() => confirmed = v ?? false),
                  title: const Text('The measured points match the beacons on the ground')),
            ]),
        save: () => api.signSurvey(widget.surveyId, surveyorName: name.text, licence: licence.text, beaconsConfirmed: confirmed));
    if (done) await _load();
  }

  Future<void> _return() async {
    final api = context.read<ApiClient>();
    final remarks = TextEditingController();
    final done = await showFormSheet(context,
        title: 'Return this survey',
        action: 'Return survey',
        fields: (_) => TextField(key: const Key('remarks'), controller: remarks, maxLines: 3, decoration: const InputDecoration(labelText: 'What needs to be done again?')),
        save: () => api.returnSurvey(widget.surveyId, remarks.text));
    if (done) await _load();
  }

  @override
  Widget build(BuildContext context) {
    final canSign = context.watch<Session>().workspace?.hasRole(Roles.surveyOfficer) ?? false;
    final s = _survey;
    return Scaffold(
      appBar: AppBar(title: Text(s == null ? 'Survey' : 'Survey of ${s.landReference}')),
      body: CardList(onRefresh: _load, children: [
        if (_error != null) Notice(_error!, tone: Tone.bad),
        if (s == null && _error == null) const LinearProgressIndicator(),
        if (s != null) ...[
          BoundarySketch(corners: s.corners, labels: [for (final b in s.beacons) b.point.label]),
          Wrap(spacing: 8, children: [Tag.status(s.status), Tag.grade(s.isTitleGrade)]),
          AreaCard(title: 'Measured size', squareMetres: s.squareMetres, plotSize: _plotSize, uncertainty: s.uncertainty),
          if (s.status == 'Returned') Notice('Returned: ${s.remarks}', tone: Tone.bad),
          for (final c in s.conflicts) Notice(c, tone: Tone.bad),
          for (final f in s.shortfalls) Notice(f, tone: Tone.warn),
          if (s.isWaiting && canSign) ...[
            if (s.isTitleGrade && s.conflicts.isEmpty) FilledButton(key: const Key('sign'), onPressed: _sign, child: const Text('Sign survey')),
            OutlinedButton(onPressed: _return, child: const Text('Return for another survey')),
          ] else if (s.isWaiting && s.isTitleGrade)
            const Notice('Waiting for a survey officer to sign.'),
          if (s.surveyorName != null) FactsCard(title: 'Signed by', rows: [('Surveyor', s.surveyorName!), ('Licence', s.surveyorLicence!), ('Date', _date(s.decidedAt!))]),
          SidesTable(s.sides),
          FactsCard(title: 'Beacons', note: 'Metres east and north, WGS 84 / UTM zone ${s.utmZone}. Not converted to the Minna datum.', rows: [
            for (final b in s.beacons) (b.point.label, '${b.easting.toStringAsFixed(3)} E\n${b.northing.toStringAsFixed(3)} N'),
          ]),
          FactsCard(title: 'How it was measured', rows: [
            ('Method', s.method.label),
            if (s.receiver != null) ('Receiver', s.receiver!),
            if (s.correctionSource != null) ('Corrections', s.correctionSource!),
            if (s.antennaHeight != null) ('Antenna height', '${s.antennaHeight!.toStringAsFixed(3)} m'),
            ('Distance around', '${s.perimeter.toStringAsFixed(2)} m'),
            if (s.misclosure != null) ('Closing check', '${(s.misclosure! * 100).toStringAsFixed(1)} cm'),
            if (s.capturedBy != null) ('Measured by', s.capturedBy!),
            ('Sent', _date(s.submittedAt)),
          ]),
        ],
      ]),
    );
  }

  String _date(DateTime d) => MaterialLocalizations.of(context).formatMediumDate(d.toLocal());
}
