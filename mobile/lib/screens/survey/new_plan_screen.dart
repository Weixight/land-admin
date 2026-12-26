import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../api/api_client.dart';
import '../../api/land_models.dart';
import '../../format.dart';
import '../../theme.dart';
import '../../widgets/photo.dart';
import '../../widgets/ui.dart';

/// Photographs a paper survey plan and says which land it is of.
class NewPlanScreen extends StatefulWidget {
  const NewPlanScreen({super.key, this.landId});
  final String? landId;

  @override
  State<NewPlanScreen> createState() => _NewPlanScreenState();
}

class _NewPlanScreenState extends State<NewPlanScreen> {
  final _name = TextEditingController(), _reference = TextEditingController();
  List<Land> _lands = const [];
  late String? _landId = widget.landId;
  Photo? _photo;
  String? _error, _uploaded;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _name.dispose();
    _reference.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final json = await context.read<ApiClient>().landJson();
      if (mounted) setState(() => _lands = [for (final l in json) Land.fromJson(l as Map<String, dynamic>)]);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _send() async {
    final photo = _photo;
    if (photo == null) return setState(() => _error = 'Take or choose a photo of the plan.');
    if (_landId == null && _reference.text.trim().isEmpty) return setState(() => _error = 'Give the new land a short reference, such as PC.');
    setState(() {
      _busy = true;
      _error = null;
    });
    final api = context.read<ApiClient>();
    try {
      // Kept after a refusal, so trying again doesn't send the photo or add the land twice.
      final file = _uploaded ??= await api.upload(photo.bytes, photo.name);
      if (_landId == null) {
        final land = await api.addLand(_reference.text.trim(), _name.text.trim());
        if (mounted) {
          setState(() {
            _lands = [..._lands, land];
            _landId = land.id;
          });
        }
      }
      final plan = await api.importPlan(_landId!, file);
      if (mounted) context.pushReplacement('/plans/${plan.id}');
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        body: PageBody(back: 'Back', children: [
          const Text('Photograph a paper plan', style: Type.h1),
          const Text('Lay the plan flat in good light, and get the whole sheet in view with the camera straight above it.'),
          PhotoField(
              picker: context.read<PhotoPicker>(),
              photo: _photo,
              onChanged: (p) => setState(() {
                    _photo = p;
                    _uploaded = null;
                  })),
          Pick<String?>('Which land is it?',
              value: _lands.any((l) => l.id == _landId) ? _landId : null,
              options: {null: 'Land that is not in the app yet', for (final l in _lands) l.id: landTitle(l)},
              onChanged: (id) => setState(() => _landId = id)),
          if (_landId == null) ...[
            Field('Its name', _name, key: const Key('land-name')),
            Field('Short reference', _reference, key: const Key('land-reference'), hint: 'goes in front of plot numbers: PC makes PC-A-001'),
          ],
          Problem(_error),
          FilledButton(key: const Key('send-plan'), onPressed: _busy ? null : _send, child: Text(_busy ? 'Sending the photo' : 'Next: place the corners')),
        ]),
      );
}
