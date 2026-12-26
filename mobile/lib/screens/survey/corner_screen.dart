import 'dart:async';
import 'dart:math' as math;

import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../api/api_client.dart';
import '../../api/land_models.dart';
import '../../api/map_models.dart';
import '../../format.dart';
import '../../survey/field_store.dart';
import '../../survey/gnss_fix.dart';
import '../../survey/phone_gps.dart';
import '../../survey/survey_equipment.dart';
import '../../survey/title_grade.dart';
import '../../survey/way_to.dart';
import '../../theme.dart';
import '../../widgets/estate_map.dart' show writeCentred;
import '../../widgets/ui.dart';

/// Leads to each corner of a land with an arrow and a distance, to place or find its beacon.
class CornerScreen extends StatefulWidget {
  const CornerScreen({super.key, required this.landId});
  final String landId;

  @override
  State<CornerScreen> createState() => _CornerScreenState();
}

class _CornerScreenState extends State<CornerScreen> {
  /// Close enough to put a beacon in, with a receiver.
  static const _onIt = 0.03;

  LandCorners? _land;
  String _title = '';
  int _corner = 0;
  final _placed = <int>{};
  final _walking = Walking();
  StreamSubscription<GnssFix>? _fixes;
  GnssFix? _fix;
  Timer? _stale;
  String? _error, _gpsError;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _fixes?.cancel();
    _stale?.cancel();
    super.dispose();
  }

  Future<void> _load() async {
    final field = context.read<FieldStore>(), api = context.read<ApiClient>();
    Future<Map<String, dynamic>> fetch(String what, Future<Map<String, dynamic>> Function() ask) async {
      try {
        final json = await ask();
        await field.cache(what, json);
        return json;
      } on ApiException catch (e) {
        final saved = e.isOffline ? await field.cached(what) : null;
        if (saved == null) rethrow;
        return saved as Map<String, dynamic>;
      }
    }

    try {
      final corners = LandCorners.fromJson(await fetch('corners.${widget.landId}', () => api.cornersJson(widget.landId)));
      final land = LandDetail.fromJson(await fetch('land.${widget.landId}', () => api.landDetailJson(widget.landId))).land;
      if (!mounted) return;
      setState(() {
        _land = corners;
        _title = landTitle(land);
        _error = null;
      });
      if (corners.positions.isNotEmpty) _listen();
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  void _listen() {
    final equipment = context.read<SurveyEquipment>();
    if (!equipment.isReady) return;
    _fixes?.cancel();
    setState(() {
      _fix = null;
      _gpsError = null;
    });
    _fixes = (equipment.isConnected ? equipment.fixes : context.read<PhoneGps>().fixes()).listen((fix) {
      if (!mounted) return;
      _stale?.cancel();
      _stale = Timer(SurveyEquipment.staleAfter * 2, () {
        if (mounted) setState(() => _fix = null);
      });
      if (fix.quality != FixQuality.none) _walking.add(fix);
      setState(() => _fix = fix.quality == FixQuality.none ? null : fix);
    }, onError: (Object e) {
      if (mounted) setState(() => _gpsError = '$e');
    });
  }

  Future<void> _device() async {
    await context.push('/receiver');
    if (mounted) _listen();
  }

  @override
  Widget build(BuildContext context) {
    final equipment = context.watch<SurveyEquipment>();
    final land = _land;
    if (land == null) {
      return Scaffold(body: PageBody(back: 'Back', children: [if (_error == null) const LinearProgressIndicator() else ...[Problem(_error), OutlinedButton(onPressed: _load, child: const Text('Try again'))]]));
    }
    final corners = land.positions;
    if (corners.isEmpty) {
      return Scaffold(
        body: PageBody(back: 'Back', children: [
          Text(_title, style: Type.h1),
          Text(land.corners.isEmpty
              ? 'This land has no digital boundary yet, so there are no corners to find.'
              : 'This boundary came from a plan whose coordinates can\'t be turned into GPS positions. Measure the corners on site once, then they can be found again.'),
        ]),
      );
    }

    final fix = _fix, phone = !equipment.isConnected;
    final way = fix == null ? null : WayTo(fix.position, corners[_corner]);
    final accuracy = fix?.horizontalAccuracy ?? 5;
    final fixed = fix != null && !phone && TitleGrade.problemWith(fix) == null;
    final here = way != null && fixed && way.metres <= _onIt;
    // The phone can't get closer than its own error, so past that the arrow would only mislead.
    final lost = way != null && !fixed && way.metres <= accuracy;
    final course = _walking.course;
    return Scaffold(
      backgroundColor: here ? Palette.plumSoft : Colors.white,
      body: PageBody(
        back: 'Back',
        bottom: here
            ? FilledButton(
                key: const Key('placed'),
                onPressed: () {
                  setState(() {
                    _placed.add(_corner);
                    final next = [for (var i = 1; i < corners.length; i++) (_corner + i) % corners.length].where((i) => !_placed.contains(i)).firstOrNull;
                    if (next != null) _corner = next;
                  });
                  if (_placed.length == corners.length) say(context, 'All beacons are placed for $_title.');
                },
                child: Text(_placed.length + 1 < corners.length ? 'Beacon placed, next corner' : 'Beacon placed'))
            : null,
        children: [
          Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(_title, style: Type.h1),
            const SizedBox(height: 4),
            Text('Corner ${_corner + 1} of ${corners.length}${_placed.contains(_corner) ? ', beacon placed' : ''}'),
          ]),
          Wrap(spacing: 6, runSpacing: 6, children: [
            for (var i = 0; i < corners.length; i++)
              Semantics(
                selected: i == _corner,
                child: OutlinedButton(
                  onPressed: () => setState(() => _corner = i),
                  style: OutlinedButton.styleFrom(
                      minimumSize: const Size(52, 48),
                      padding: EdgeInsets.zero,
                      backgroundColor: i == _corner ? Palette.plumSoft : Colors.white,
                      foregroundColor: Palette.ink,
                      side: BorderSide(color: i == _corner ? Palette.plum : const Color(0xFFB5AAB9))),
                  child: Text(_placed.contains(i) ? '${i + 1} ✓' : '${i + 1}'),
                ),
              ),
          ]),
          if (!equipment.isReady) ...[
            const Notice('Choose what to find the corner with.'),
            FilledButton(key: const Key('choose-device'), onPressed: _device, child: const Text('Connect the survey device')),
          ] else if (_gpsError != null) ...[
            Notice(_gpsError!, tone: Tone.bad),
            OutlinedButton(onPressed: _listen, child: const Text('Try again')),
          ] else ...[
            SizedBox(
              height: (MediaQuery.sizeOf(context).height * 0.36).clamp(200, 340),
              child: Semantics(
                label: here ? 'On the corner' : way == null ? 'Waiting for a position' : 'Arrow to the corner',
                image: true,
                child: CustomPaint(size: Size.infinite, painter: _DialPainter(turn: way == null || lost ? null : way.bearing - (course ?? 0), north: -(course ?? 0), here: here)),
              ),
            ),
            Column(children: [
              Text(way == null ? 'Waiting' : _far(way.metres), style: Type.big.copyWith(fontSize: 44)),
              const SizedBox(height: 6),
              Text(
                way == null
                    ? 'Stay in the open until there is a position.'
                    : here
                        ? 'You are on the corner. Place the beacon here.'
                        : lost
                            ? 'You are within the ${phone ? 'phone\'s' : 'device\'s'} accuracy of about ${accuracy < 1 ? '${(accuracy * 100).round()} cm' : '${accuracy.round()} m'}.'
                            : course == null
                                ? 'It is to the ${way.compass}. Start walking and the arrow turns with you.'
                                : '${WayTo.turn(way.bearing - course)}, ${way.compass}',
                textAlign: TextAlign.center,
              ),
            ]),
            if (phone) const Notice('Phone GPS only brings you near the corner. Don\'t place a beacon with it.', tone: Tone.warn),
            if (!phone && fix != null && !fixed) Notice(TitleGrade.problemWith(fix)!, tone: Tone.warn),
            if (equipment.isPractice) const Notice('Practice only. These positions are made up.', tone: Tone.warn),
          ],
          if (land.source != 'Survey')
            Text(land.source == 'Layout' ? 'These corners come from the layout. A licensed surveyor must approve it before beacons go in.' : 'These corners come from a paper plan that has not been checked on site.', style: Type.small),
        ],
      ),
    );
  }
}

String _far(double metres) => metres < 1
    ? '${(metres * 100).round()} cm'
    : metres < 100
        ? '${metres.toStringAsFixed(1)} m'
        : metres < 10000
            ? '${metres.round()} m'
            : '${(metres / 1000).round()} km';

class _DialPainter extends CustomPainter {
  _DialPainter({required this.turn, required this.north, required this.here});

  /// Degrees from straight up. Null when there is nothing to point at.
  final double? turn;
  final double north;
  final bool here;

  @override
  void paint(Canvas canvas, Size size) {
    final k = math.min(size.width, size.height) / 320;
    canvas
      ..translate(size.width / 2, size.height / 2)
      ..scale(k);
    Paint line(Color c, double w) => Paint()
      ..color = c
      ..style = PaintingStyle.stroke
      ..strokeWidth = w;
    canvas
      ..drawCircle(Offset.zero, 150, Paint()..color = Colors.white)
      ..drawCircle(Offset.zero, 150, line(Palette.plum, 3))
      ..drawCircle(Offset.zero, 96, line(const Color(0xFFC9C0CD), 2))
      ..drawCircle(Offset.zero, 42, line(const Color(0xFFC9C0CD), 2));
    final n = (north - 90) * math.pi / 180;
    writeCentred(canvas, 'N', const TextStyle(fontFamily: 'Archivo', fontSize: 20, fontWeight: FontWeight.w700, color: Palette.ink), Offset(math.cos(n), math.sin(n)) * 134);
    if (here) {
      canvas
        ..drawCircle(Offset.zero, 42, Paint()..color = Palette.red)
        ..drawPath(
            Path()
              ..moveTo(-18, 2)
              ..lineTo(-5, 15)
              ..lineTo(20, -13),
            line(Colors.white, 8));
    } else if (turn != null) {
      canvas
        ..rotate(turn! * math.pi / 180)
        ..drawPath(Path()..addPolygon(const [Offset(0, -118), Offset(40, -32), Offset(0, -54), Offset(-40, -32)], true), Paint()..color = Palette.red);
    }
  }

  @override
  bool shouldRepaint(_DialPainter old) => old.turn != turn || old.north != north || old.here != here;
}
