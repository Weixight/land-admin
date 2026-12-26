import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';
import 'package:uuid/uuid.dart';

import '../../survey/field_store.dart';
import '../../survey/survey_draft.dart';
import '../../survey/survey_equipment.dart';

/// Measures a land from start to stored survey: picks the device if none is chosen, then goes round the corners. A
/// survey left half done is carried on.
Future<void> measureLand(BuildContext context, {required String landId, required String title}) async {
  final equipment = context.read<SurveyEquipment>();
  final field = context.read<FieldStore>();
  final router = GoRouter.of(context);

  final draft = await field.draft(landId);
  if (draft == null || draft.points.isEmpty) {
    if (!equipment.isReady && await router.push<bool>('/receiver?next=${Uri.encodeQueryComponent(title)}') != true) return;
    final phone = !equipment.isConnected;
    await field.saveDraft(
        landId,
        SurveyDraft(
          id: const Uuid().v4(),
          method: phone ? SurveyMethod.phoneGps : equipment.method,
          receiver: phone ? null : equipment.link!.name,
          antennaHeight: phone ? null : equipment.antennaHeight,
        ));
  }
  final surveyId = await router.push<String>('/land/$landId/capture');
  if (surveyId != null) await router.push('/surveys/$surveyId');
}
