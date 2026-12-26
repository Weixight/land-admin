import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../api/api_client.dart';
import '../../api/land_models.dart';
import '../../api/models.dart';
import '../../format.dart';
import '../../state/session.dart';
import '../../survey/area_units.dart';
import '../../widgets/estate_map.dart';
import '../../widgets/form_sheet.dart';
import '../../widgets/survey_facts.dart';
import '../../widgets/ui.dart';

/// A stored survey with the server's figures, and the surveyor's decision on it.
class SurveyScreen extends StatefulWidget {
  const SurveyScreen({super.key, required this.surveyId});
  final String surveyId;

  @override
  State<SurveyScreen> createState() => _SurveyScreenState();
}

class _SurveyScreenState extends State<SurveyScreen> {
  Survey? _survey;
  double _plotSize = AreaUnit.defaultPlot;
  String _title = '';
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
        _title = landTitle(land);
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
              const Text('Signing sets the boundary of this land. Your name and licence number are kept in the activity log.'),
              const SizedBox(height: 16),
              Field('Surveyor\'s full name', name, key: const Key('surveyor-name')),
              const SizedBox(height: 12),
              Field('Licence number', licence, key: const Key('licence')),
              CheckboxListTile(
                  key: const Key('confirm-beacons'),
                  contentPadding: EdgeInsets.zero,
                  controlAffinity: ListTileControlAffinity.leading,
                  value: confirmed,
                  onChanged: (v) => setState(() => confirmed = v ?? false),
                  title: const Text('The measured points match the corners on the ground')),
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
        fields: (_) => Field('What needs to be done again?', remarks, key: const Key('remarks'), lines: 3),
        save: () => api.returnSurvey(widget.surveyId, remarks.text));
    if (done) await _load();
  }

  @override
  Widget build(BuildContext context) {
    final canSign = context.watch<Session>().workspace?.hasRole(Roles.surveyOfficer) ?? false;
    final s = _survey;
    if (s == null) {
      return Scaffold(body: PageBody(back: 'Back', children: [if (_error == null) const LinearProgressIndicator() else ...[Problem(_error), OutlinedButton(onPressed: _load, child: const Text('Try again'))]]));
    }
    final signable = s.isTitleGrade && s.conflicts.isEmpty;
    return Scaffold(
      body: SafeArea(
        bottom: false,
        child: Column(children: [
          SizedBox(height: (MediaQuery.sizeOf(context).height * 0.32).clamp(180, 320), child: SurveyMap(corners: s.corners, closed: true, showSides: true)),
          Expanded(
            child: PageBody(back: 'Back', onRefresh: _load, children: [
              if (_error != null) Problem(_error),
              MeasuredSize(title: 'Survey of $_title', squareMetres: s.squareMetres, plotSize: _plotSize, uncertainty: s.uncertainty),
              switch (s.status) {
                'Signed' => Notice('Signed by ${s.surveyorName}. This is the land\'s boundary.', tone: Tone.good),
                'Returned' => Notice('Returned: ${s.remarks}', tone: Tone.bad),
                'Superseded' => const Notice('A later survey has replaced this one.'),
                _ => signable ? const Notice('Saved. A licensed surveyor must check and sign it.', tone: Tone.good) : const Notice('Saved as a sketch. It can\'t be signed as a title survey.', tone: Tone.warn),
              },
              for (final c in s.conflicts) Notice(c, tone: Tone.bad),
              for (final f in s.shortfalls) Notice(f, tone: Tone.warn),
              if (s.isWaiting && canSign) ...[
                if (signable) FilledButton(key: const Key('sign'), onPressed: _sign, child: const Text('Sign survey')),
                OutlinedButton(onPressed: _return, child: const Text('Return for another survey')),
              ],
              if (s.surveyorName != null) Facts(title: 'Signed by', [('Surveyor', s.surveyorName!), ('Licence', s.surveyorLicence!), ('Date', day(s.decidedAt!.toLocal()))]),
              Facts(title: 'How it was measured', [
                ('Method', s.method.label),
                if (s.receiver != null) ('Receiver', s.receiver!),
                if (s.correctionSource != null) ('Corrections', s.correctionSource!),
                if (s.antennaHeight != null) ('Antenna height', '${s.antennaHeight!.toStringAsFixed(3)} m'),
                ('Perimeter', '${s.perimeter.toStringAsFixed(2)} m'),
                if (s.misclosure != null) ('Closing check', '${(s.misclosure! * 100).toStringAsFixed(1)} cm'),
                if (s.capturedBy != null) ('Measured by', s.capturedBy!),
                ('Sent', day(s.submittedAt.toLocal())),
              ]),
              SidesTable(s.sides),
              Facts(title: 'Corners', note: 'Metres east and north, WGS 84 / UTM zone ${s.utmZone}. Not converted to the Minna datum.', [
                for (final b in s.beacons) (b.point.label, '${b.easting.toStringAsFixed(3)} E\n${b.northing.toStringAsFixed(3)} N'),
              ]),
            ]),
          ),
        ]),
      ),
    );
  }
}
