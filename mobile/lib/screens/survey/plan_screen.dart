import 'dart:async';
import 'dart:math' as math;
import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../api/api_client.dart';
import '../../api/map_models.dart';
import '../../api/models.dart';
import '../../format.dart';
import '../../state/session.dart';
import '../../survey/area_units.dart';
import '../../theme.dart';
import '../../widgets/estate_map.dart';
import '../../widgets/ui.dart';

const _grids = {
  'Wgs84Utm31': 'WGS 84, UTM zone 31 (west)',
  'Wgs84Utm32': 'WGS 84, UTM zone 32 (middle)',
  'Wgs84Utm33': 'WGS 84, UTM zone 33 (east)',
  'MinnaUtm31': 'Minna, UTM zone 31',
  'MinnaUtm32': 'Minna, UTM zone 32',
  'MinnaUtm33': 'Minna, UTM zone 33',
  'MinnaWestBelt': 'Minna, west belt',
  'MinnaMidBelt': 'Minna, mid belt',
  'MinnaEastBelt': 'Minna, east belt',
};

/// Traces the corners on the photo of a paper plan. The server works out every figure.
class PlanScreen extends StatefulWidget {
  const PlanScreen({super.key, required this.planId});
  final String planId;

  @override
  State<PlanScreen> createState() => _PlanScreenState();
}

class _PlanScreenState extends State<PlanScreen> {
  final _length = TextEditingController(), _bearing = TextEditingController(), _stated = TextEditingController();
  final _e1 = TextEditingController(), _n1 = TextEditingController(), _e2 = TextEditingController(), _n2 = TextEditingController();
  PaperPlan? _plan, _result;
  ui.Image? _image;
  List<Offset> _pins = const [];
  bool _byCoordinates = false, _feet = false, _busy = false;
  String _grid = 'Wgs84Utm31';
  AreaUnit _statedUnit = AreaUnit.squareMetre;
  String? _error, _why;
  Timer? _wait;
  int _turn = 0;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _wait?.cancel();
    for (final c in [_length, _bearing, _stated, _e1, _n1, _e2, _n2]) {
      c.dispose();
    }
    _image?.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    final api = context.read<ApiClient>();
    try {
      final plan = await api.plan(widget.planId);
      ui.Image? image;
      if (plan.contentType != 'application/pdf') image = await _decode(await api.planFile(widget.planId));
      if (!mounted) return;
      setState(() {
        _plan = plan;
        _image = image;
        _error = null;
        if (image != null) _restore(plan, Size(image.width.toDouble(), image.height.toDouble()));
      });
      _work();
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  static Future<ui.Image?> _decode(Uint8List bytes) async {
    try {
      final codec = await ui.instantiateImageCodec(bytes);
      return (await codec.getNextFrame()).image;
    } on Exception {
      return null;
    }
  }

  /// Puts back what was traced last time, or starts with a rectangle.
  void _restore(PaperPlan plan, Size size) {
    String text(Object? v) => v == null ? '' : v is num && v == v.roundToDouble() ? '${v.round()}' : '$v';
    final trace = plan.entry?['trace'] as Map<String, dynamic>?;
    _pins = trace == null
        ? [for (final (x, y) in const [(.2, .75), (.2, .25), (.7, .25), (.7, .75)]) Offset(x * size.width, y * size.height)]
        : [for (final c in (trace['corners'] as List).cast<Map<String, dynamic>>()) Offset((c['x'] as num).toDouble(), (c['y'] as num).toDouble())];
    if (plan.stated != null) _stated.text = text(plan.stated);
    if (trace == null) return;
    _feet = plan.entry!['lengthUnit'] == 'Foot';
    if (_grids.containsKey(plan.entry!['grid'])) _grid = plan.entry!['grid'] as String;
    if (trace['controls'] case final List controls when controls.length >= 2) {
      _byCoordinates = true;
      _e1.text = text((controls[0] as Map)['easting']);
      _n1.text = text((controls[0] as Map)['northing']);
      _e2.text = text((controls[1] as Map)['easting']);
      _n2.text = text((controls[1] as Map)['northing']);
    }
    if (trace['knownSide'] case final Map side) {
      _length.text = text(side['distance']);
      _bearing.text = text(side['bearing']);
    }
  }

  static double? _number(TextEditingController c) => switch (double.tryParse(c.text.replaceAll(',', '').trim())) { final v? when v.isFinite => v, _ => null };

  /// What to send, or the reason there is nothing to send yet.
  (Map<String, dynamic>?, String?) _request() {
    if (_pins.length < 3) return (null, null);
    final corners = [for (final (i, p) in _pins.indexed) {'label': '${i + 1}', 'x': p.dx, 'y': p.dy}];
    final a = _pins[0], b = _pins[1];
    Map<String, dynamic> body(String grid, Map<String, dynamic> scale) => {'method': 'Traced', 'grid': grid, 'lengthUnit': _feet ? 'Foot' : 'Metre', 'trace': {'corners': corners, ...scale}};
    if (_byCoordinates) {
      final figures = [_e1, _n1, _e2, _n2].map(_number).toList();
      if (figures.contains(null)) return (null, 'Enter the coordinates of corners 1 and 2.');
      return (
        body(_grid, {
          'controls': [
            {'x': a.dx, 'y': a.dy, 'easting': figures[0], 'northing': figures[1]},
            {'x': b.dx, 'y': b.dy, 'easting': figures[2], 'northing': figures[3]},
          ]
        }),
        null
      );
    }
    final length = _number(_length);
    if (length == null || length <= 0) return (null, 'Enter the distance from corner 1 to corner 2 to get the area.');
    final bearing = _bearing.text.trim();
    return (body('Local', {'knownSide': {'fromX': a.dx, 'fromY': a.dy, 'toX': b.dx, 'toY': b.dy, 'distance': length, 'bearing': bearing.isEmpty ? null : bearing}}), null);
  }

  void _soon() {
    _wait?.cancel();
    _turn++;
    setState(() => _result = null);
    _wait = Timer(const Duration(milliseconds: 400), _work);
  }

  Future<void> _work() async {
    if (_plan?.status == 'Adopted' || _image == null) return;
    final mine = ++_turn;
    final (body, why) = _request();
    setState(() => _why = why);
    if (body == null) return;
    try {
      final result = await context.read<ApiClient>().previewPlan(widget.planId, body);
      if (mounted && mine == _turn) setState(() => _result = result);
    } on ApiException catch (e) {
      if (mounted && mine == _turn) setState(() => _why = e.message);
    }
  }

  Future<void> _save({required bool adopt}) async {
    final (body, why) = _request();
    if (body == null) return setState(() => _why = why);
    setState(() {
      _busy = true;
      _error = null;
    });
    final api = context.read<ApiClient>();
    try {
      await api.describePlan(_plan!, stated: _number(_stated), unit: _statedUnit);
      await api.savePlan(widget.planId, body);
      if (adopt) await api.adoptPlan(widget.planId);
      if (!mounted) return;
      say(context, adopt ? 'The plan is digital now, and it is the land\'s boundary.' : 'Saved as a draft.');
      adopt ? context.go('/land?estate=${_plan!.landId}') : (context.canPop() ? context.pop() : context.go('/survey'));
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final plan = _plan, image = _image;
    if (plan == null) {
      return Scaffold(body: PageBody(back: 'Back', children: [if (_error == null) const LinearProgressIndicator() else ...[Problem(_error), OutlinedButton(onPressed: _load, child: const Text('Try again'))]]));
    }
    final workspace = context.watch<Session>().workspace;
    final canWork = (workspace?.hasAnyRole(Roles.measuresLand) ?? false) && plan.status != 'Adopted';
    final canAdopt = workspace?.hasAnyRole(Roles.adoptsPlans) ?? false;
    if (image == null) {
      return Scaffold(body: PageBody(back: 'Back', children: [Text('Plan of ${plan.landReference}', style: Type.h1), const Text('This plan is a PDF or another file the phone can\'t show. Open it in the web app to digitise it.')]));
    }

    final r = _result, stated = _number(_stated), typed = plan.entry != null && plan.entry!['method'] != 'Traced';
    final ready = r != null && r.blocker == null && r.conflicts.isEmpty;
    return Scaffold(
      body: SafeArea(
        bottom: false,
        child: Column(children: [
          SizedBox(
            height: (MediaQuery.sizeOf(context).height * 0.4).clamp(220, 460),
            child: TracedScan(
                image: image,
                pins: _pins,
                onChanged: canWork
                    ? (pins) {
                        _pins = pins;
                        _soon();
                      }
                    : null),
          ),
          Expanded(
            child: PageBody(back: 'Back', gap: 12, children: [
              Text(canWork ? 'Digitise a paper plan' : 'Plan of ${plan.landReference}', style: Type.h2),
              if (!canWork) ...[
                Notice(plan.status == 'Adopted' ? 'This plan is in use as the land\'s boundary.' : 'A draft boundary.'),
                if (plan.squareMetres != null) Fact('Area', sizeOf(plan.squareMetres!)),
              ] else ...[
                if (typed) const Notice('This plan was typed in on the web. Saving here replaces those figures with your tracing.', tone: Tone.warn),
                const Text('Drag each number onto its beacon. Pinch to look closer. Tap a small white dot to add a corner.'),
                if (_pins.length > 3)
                  Align(
                      alignment: Alignment.centerLeft,
                      child: TextButton(
                          onPressed: () {
                            _pins = _pins.sublist(0, _pins.length - 1);
                            _soon();
                          },
                          child: Text('Remove corner ${_pins.length}'))),
                const Text('What can you read on the plan?', style: Type.h3),
                Choices(value: _byCoordinates, options: const {false: 'The length of a side', true: 'Coordinates of two corners'}, onChanged: (v) {
                  _byCoordinates = v;
                  _soon();
                }),
                if (_byCoordinates) ...[
                  Pick('Coordinates on the plan', value: _grid, options: _grids, onChanged: (g) {
                    _grid = g!;
                    _soon();
                  }),
                  Pair(Field('Corner 1 easting', _e1, keyboard: Field.decimal, onChanged: (_) => _soon()), Field('Northing', _n1, keyboard: Field.decimal, onChanged: (_) => _soon())),
                  Pair(Field('Corner 2 easting', _e2, keyboard: Field.decimal, onChanged: (_) => _soon()), Field('Northing', _n2, keyboard: Field.decimal, onChanged: (_) => _soon())),
                  if (_grid.startsWith('Minna')) const Text('Minna plans keep their exact shape and size, but can\'t be found by GPS until the corners are measured on site.', style: Type.small),
                ] else ...[
                  Field('Distance from corner 1 to 2', _length, key: const Key('length'), keyboard: Field.decimal, onChanged: (_) => _soon()),
                  Pair(
                    Pick('Measured in', value: _feet, options: const {false: 'Metres', true: 'Feet'}, onChanged: (v) {
                      _feet = v!;
                      _soon();
                    }),
                    Field('Bearing', _bearing, hint: 'if written', keyboard: TextInputType.visiblePassword, onChanged: (_) => _soon()),
                  ),
                  const Text('A length gives the shape and size, but not where the land is.', style: Type.small),
                ],
                Pair(
                  Field('Area on the plan', _stated, keyboard: Field.decimal, onChanged: (_) => setState(() {})),
                  Pick('Unit', value: _statedUnit, options: const {AreaUnit.squareMetre: 'm²', AreaUnit.hectare: 'Hectares', AreaUnit.acre: 'Acres'}, onChanged: (u) => setState(() => _statedUnit = u!)),
                ),
                Row(mainAxisAlignment: MainAxisAlignment.spaceBetween, children: [const Text('Area'), Text(r?.squareMetres == null ? 'Not yet' : '${formatNumber(r!.squareMetres!, 0)} m²', style: Type.h2)]),
                _verdict(r?.squareMetres, stated == null || stated <= 0 ? null : stated * _statedUnit.squareMetres(1)),
                if (r != null) ...[
                  // The server compares the area too, but with the one saved before.
                  for (final w in r.warnings.where((w) => !w.startsWith('The plan states'))) Notice(w, tone: Tone.warn),
                  for (final c in [?r.blocker, ...r.conflicts]) Notice(c, tone: Tone.bad),
                ],
                Problem(_error),
                if (canAdopt) FilledButton(key: const Key('adopt'), onPressed: _busy || !ready ? null : () => _save(adopt: true), child: const Text('Save the digital boundary')),
                OutlinedButton(key: const Key('draft'), onPressed: _busy || r == null ? null : () => _save(adopt: false), child: Text(canAdopt ? 'Save as a draft' : 'Save for a surveyor or manager')),
                const Text('It stays marked as a paper plan until a licensed surveyor confirms the corners on site.', style: Type.small),
              ],
            ]),
          ),
        ]),
      ),
    );
  }

  Widget _verdict(double? area, double? printed) {
    if (_why != null) return Problem(_why);
    if (area == null) return const SizedBox.shrink();
    if (printed == null) return const Text('Compare this with the area on the plan.');
    final off = 100 * (area - printed) / printed, good = off.abs() <= 1;
    return Text(good ? 'Matches the area on the plan.' : '${formatNumber(off.abs(), 1)}% ${off > 0 ? 'more' : 'less'} than the plan. Check each corner.',
        style: TextStyle(fontWeight: FontWeight.w600, color: good ? Palette.good : Palette.error));
  }
}

/// The photo with the numbered corners on it, in the photo's own pixels.
class TracedScan extends StatefulWidget {
  const TracedScan({super.key, required this.image, required this.pins, this.onChanged});
  final ui.Image image;
  final List<Offset> pins;
  final ValueChanged<List<Offset>>? onChanged;

  @override
  State<TracedScan> createState() => _TracedScanState();
}

class _TracedScanState extends State<TracedScan> {
  Size _box = Size.zero;
  double _zoom = 1;
  late Offset _middle = Offset(widget.image.width / 2, widget.image.height / 2);
  late List<Offset> _pins = widget.pins;
  int? _held;
  double _startZoom = 1;
  Offset _grabbed = Offset.zero;

  @override
  void didUpdateWidget(TracedScan old) {
    super.didUpdateWidget(old);
    if (_held == null) _pins = widget.pins;
  }

  double get _scale => math.min(_box.width / widget.image.width, _box.height / widget.image.height) * _zoom;
  Offset _onScreen(Offset p) => _box.center(Offset.zero) + (p - _middle) * _scale;
  Offset _onScan(Offset at) => _middle + (at - _box.center(Offset.zero)) / _scale;
  Offset _half(int i) => (_pins[i] + _pins[(i + 1) % _pins.length]) / 2;

  int? _nearest(Offset at, Iterable<Offset> spots, double reach) {
    int? best;
    var least = reach;
    for (final (i, s) in spots.indexed) {
      final d = (_onScreen(s) - at).distance;
      if (d < least) (best, least) = (i, d);
    }
    return best;
  }

  void _start(ScaleStartDetails d) {
    _startZoom = _zoom;
    _grabbed = _onScan(d.localFocalPoint);
    _held = widget.onChanged == null || d.pointerCount > 1 ? null : _nearest(d.localFocalPoint, _pins, 30);
  }

  void _update(ScaleUpdateDetails d) => setState(() {
        if (_held case final i? when d.pointerCount == 1) {
          final p = _onScan(d.localFocalPoint);
          _pins = [..._pins]..[i] = Offset(p.dx.clamp(0, widget.image.width.toDouble()), p.dy.clamp(0, widget.image.height.toDouble()));
          return;
        }
        _zoom = (_startZoom * d.scale).clamp(1, 12);
        _middle = _zoom == 1 ? Offset(widget.image.width / 2, widget.image.height / 2) : _grabbed - (d.localFocalPoint - _box.center(Offset.zero)) / _scale;
      });

  void _end() {
    final moved = _held != null;
    _held = null;
    if (moved) widget.onChanged!(_pins);
  }

  void _tap(Offset at) {
    if (widget.onChanged == null || _nearest(at, _pins, 24) != null) return;
    final i = _nearest(at, [for (var i = 0; i < _pins.length; i++) _half(i)], 24);
    if (i == null) return;
    setState(() => _pins = [..._pins]..insert(i + 1, _half(i)));
    widget.onChanged!(_pins);
  }

  void _zoomBy(double by) => setState(() {
        _zoom = (_zoom * by).clamp(1, 12);
        if (_zoom == 1) _middle = Offset(widget.image.width / 2, widget.image.height / 2);
      });

  @override
  Widget build(BuildContext context) => LayoutBuilder(builder: (context, box) {
        _box = box.biggest;
        return Stack(fit: StackFit.expand, children: [
          Semantics(
            label: 'Paper plan with ${_pins.length} traced corners',
            image: true,
            child: GestureDetector(
              key: const Key('scan-image'),
              onTapUp: (d) => _tap(d.localPosition),
              onScaleStart: _start,
              onScaleUpdate: _update,
              onScaleEnd: (_) => _end(),
              child: ClipRect(child: CustomPaint(painter: _ScanPainter(this, editable: widget.onChanged != null))),
            ),
          ),
          Positioned(
              right: 12,
              bottom: 12,
              child: Row(spacing: 6, children: [
                MapButton(icon: Icons.remove, label: 'Zoom out', onPressed: () => _zoomBy(1 / 1.6)),
                MapButton(icon: Icons.add, label: 'Zoom in', onPressed: () => _zoomBy(1.6)),
              ])),
        ]);
      });
}

class _ScanPainter extends CustomPainter {
  _ScanPainter(this.scan, {required this.editable});
  final _TracedScanState scan;
  final bool editable;

  @override
  void paint(Canvas canvas, Size size) {
    canvas.drawRect(Offset.zero & size, Paint()..color = const Color(0xFFCFC9D3));
    final image = scan.widget.image, whole = Rect.fromLTWH(0, 0, image.width.toDouble(), image.height.toDouble());
    canvas.drawImageRect(image, whole, Rect.fromPoints(scan._onScreen(whole.topLeft), scan._onScreen(whole.bottomRight)), Paint()..filterQuality = FilterQuality.medium);
    final pins = scan._pins.map(scan._onScreen).toList();
    if (pins.length < 2) return;
    Paint line(Color c, double w) => Paint()
      ..color = c
      ..style = PaintingStyle.stroke
      ..strokeWidth = w;
    final shape = Path()..addPolygon(pins, true);
    canvas
      ..drawPath(shape, Paint()..color = Palette.plum.withValues(alpha: 0.12))
      ..drawPath(shape, line(Palette.plum, 2.5));
    if (editable) {
      for (var i = 0; i < pins.length; i++) {
        final half = scan._onScreen(scan._half(i));
        canvas
          ..drawCircle(half, 6, Paint()..color = Colors.white)
          ..drawCircle(half, 6, line(Palette.plum, 2));
      }
    }
    for (final (i, p) in pins.indexed) {
      // A ring with a hole, so the beacon under it can still be seen, and its number out of the finger's way.
      final tag = Rect.fromCenter(center: p + const Offset(22, -20), width: 24, height: 22);
      canvas
        ..drawCircle(p, 10, line(Colors.white, 6))
        ..drawCircle(p, 10, line(Palette.plum, 3))
        ..drawCircle(p, 1.6, Paint()..color = Palette.red)
        ..drawRRect(RRect.fromRectAndRadius(tag, const Radius.circular(4)), Paint()..color = Palette.plum);
      writeCentred(canvas, '${i + 1}', const TextStyle(fontFamily: 'Archivo', fontSize: 14, fontWeight: FontWeight.w700, color: Colors.white), tag.center);
    }
  }

  @override
  bool shouldRepaint(_ScanPainter old) => true;
}
