import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../api/api_client.dart';
import '../../api/land_models.dart';
import '../../api/map_models.dart';
import '../../api/models.dart';
import '../../format.dart';
import '../../state/session.dart';
import '../../survey/field_store.dart';
import '../../survey/survey_equipment.dart';
import '../../theme.dart';
import '../../widgets/ui.dart';
import 'survey_flow.dart';

/// Where all measuring starts, and what is still waiting to be finished or signed.
class SurveyHubScreen extends StatefulWidget {
  const SurveyHubScreen({super.key});

  @override
  State<SurveyHubScreen> createState() => _SurveyHubScreenState();
}

class _SurveyHubScreenState extends State<SurveyHubScreen> {
  List<SurveyRecord> _records = const [];
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final records = await context.read<ApiClient>().surveyRecords();
      if (mounted) {
        setState(() {
          _records = records;
          _error = null;
        });
      }
    } on ApiException catch (e) {
      // Measuring works without a network, so this isn't in the way.
      if (mounted) setState(() => _error = e.isOffline ? null : e.message);
    }
  }

  Future<List<Land>> _lands() async {
    final field = context.read<FieldStore>();
    Object? json;
    try {
      json = await context.read<ApiClient>().landJson();
      await field.cache('land', json);
    } on ApiException catch (e) {
      json = e.isOffline ? await field.cached('land') : null;
      if (json == null && mounted) say(context, e.message);
    }
    return [for (final l in json as List? ?? const []) Land.fromJson(l as Map<String, dynamic>)];
  }

  Future<void> _whole() async {
    final lands = await _lands();
    if (!mounted || lands.isEmpty) return;
    final land = lands.length == 1
        ? lands.first
        : await showModalBottomSheet<Land>(
            context: context,
            useSafeArea: true,
            isScrollControlled: true,
            builder: (context) => ListView(shrinkWrap: true, padding: const EdgeInsets.fromLTRB(20, 24, 20, 20), children: [
              const Text('Which land?', style: Type.h2),
              for (final l in lands) OpenRow(title: landTitle(l), about: l.squareMetres > 0 ? sizeOf(l.squareMetres) : null, onTap: () => Navigator.pop(context, l)),
            ]),
          );
    if (land == null || !mounted) return;
    await measureLand(context, landId: land.id, title: landTitle(land));
    if (mounted) await _load();
  }

  void _onTheMap(String then) {
    say(context, 'Tap a plot, then “$then”.');
    context.go('/land');
  }

  Future<void> _open(String path) async {
    await context.push(path);
    if (mounted) await _load();
  }

  @override
  Widget build(BuildContext context) {
    final equipment = context.watch<SurveyEquipment>();
    final canMeasure = context.watch<Session>().workspace?.hasAnyRole(Roles.measuresLand) ?? false;
    final open = _records.where((r) => r.isOpen).toList();
    return Scaffold(
      body: PageBody(onRefresh: _load, gap: 18, children: [
        const Text('Survey', style: Type.h1),
        if (canMeasure) _device(equipment),
        Panel([
          const Text('What do you want to do?', style: Type.h3),
          if (canMeasure) ...[
            OpenRow(key: const Key('whole'), leading: const IconTile(Icons.map_outlined, Hue.land), title: 'The whole estate', about: 'Walk the outer boundary', onTap: _whole),
            OpenRow(leading: const IconTile(Icons.straighten, Hue.land), title: 'One subscriber\'s land', about: 'Choose it on the map first', onTap: () => _onTheMap('Measure it')),
          ],
          OpenRow(leading: const IconTile(Icons.place_outlined, Hue.gold), title: 'Find a corner', about: 'Walk to the spot and place the beacon', onTap: () => _onTheMap('Find its corners')),
          if (canMeasure)
            OpenRow(
                key: const Key('scan'), leading: const IconTile(Icons.photo_camera_outlined, Hue.teal), title: 'Photograph a paper plan', about: 'Turn it into a digital boundary', onTap: () => _open('/plans/new')),
        ]),
        Problem(_error),
        if (open.isNotEmpty)
          Panel([
            const Text('To check or finish', style: Type.h3),
            for (final r in open)
              OpenRow(
                leading: r.isPlan ? const IconTile(Icons.description_outlined, Hue.gold) : const IconTile(Icons.verified_user_outlined, Hue.plum),
                title: r.landName,
                about: '${r.isPlan ? r.status == 'Imported' ? 'Paper plan, not digital yet' : 'Paper plan, draft boundary' : 'Survey, waiting for a surveyor'}\n'
                    '${day(r.addedAt.toLocal())}${r.squareMetres == null ? '' : ', ${sizeOf(r.squareMetres!)}'}',
                onTap: () => _open(r.isPlan ? '/plans/${r.id}' : '/surveys/${r.id}'),
              ),
          ]),
      ]),
    );
  }

  Widget _device(SurveyEquipment e) {
    final fix = e.latest, accuracy = fix?.horizontalAccuracy;
    final (name, note) = e.isConnected
        ? (e.link!.name, accuracy == null ? 'Connected, waiting for positions' : 'Connected, accurate to ${(accuracy * 100).toStringAsFixed(1)} cm')
        : e.usesPhone
            ? ('Phone GPS', 'Rough position only, 3 to 5 m')
            : ('No survey device yet', e.lostMessage ?? 'Tap to connect one');
    final ink = e.isReady ? Colors.white : Palette.ink;
    return Material(
      color: e.isReady ? Palette.plum : Colors.white,
      borderRadius: BorderRadius.circular(14),
      child: InkWell(
        key: const Key('device'),
        borderRadius: BorderRadius.circular(8),
        onTap: () => _open('/receiver'),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Row(spacing: 14, children: [
            CustomPaint(size: const Size(36, 52), painter: _ReceiverPainter(ink)),
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(name, style: TextStyle(color: ink, fontSize: 17, fontWeight: FontWeight.w700)),
                Text(note, style: TextStyle(color: ink)),
              ]),
            ),
          ]),
        ),
      ),
    );
  }
}

/// A receiver on its pole.
class _ReceiverPainter extends CustomPainter {
  _ReceiverPainter(this.ink);
  final Color ink;

  @override
  void paint(Canvas canvas, Size size) {
    Paint line(double w) => Paint()
      ..color = ink
      ..style = PaintingStyle.stroke
      ..strokeWidth = w;
    final dome = Path()
      ..moveTo(4, 16)
      ..quadraticBezierTo(4, 3, 18, 3)
      ..quadraticBezierTo(32, 3, 32, 16)
      ..close();
    canvas
      ..drawLine(const Offset(18, 20), const Offset(18, 50), line(4))
      ..drawPath(dome, Paint()..color = Colors.white)
      ..drawPath(dome, line(2.5))
      ..drawRRect(RRect.fromRectAndRadius(const Rect.fromLTWH(2, 15, 32, 7), const Radius.circular(2.5)), Paint()..color = Palette.ochre);
  }

  @override
  bool shouldRepaint(_ReceiverPainter old) => old.ink != ink;
}
