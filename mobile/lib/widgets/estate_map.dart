import 'dart:math' as math;

import 'package:flutter/semantics.dart';
import 'package:material_ui/material_ui.dart';

import '../api/plot_state.dart';
import '../survey/geodesy.dart';
import '../theme.dart';

/// One piece of land to draw.
class MapPlot {
  MapPlot({required this.id, required this.label, required this.corners, this.name = '', this.state = PlotState.available});

  final String id, label, name;
  final PlotState state;
  final List<PlanePoint> corners;

  late final double area = polygonArea(corners);
  late final double width = corners.map((p) => p.east).reduce(math.max) - corners.map((p) => p.east).reduce(math.min);
  late final PlanePoint centre = polygonCentre(corners);

  /// Label height in metres: large enough to fill the plot, never wider than it.
  late final double font = math.min(math.sqrt(area) * 0.22, width * 1.3 / label.length);
}

double _twice(PlanePoint a, PlanePoint b, PlanePoint o) => (a.east - o.east) * (b.north - o.north) - (b.east - o.east) * (a.north - o.north);

double polygonArea(List<PlanePoint> p) {
  var sum = 0.0;
  for (var i = 0; i < p.length; i++) {
    sum += _twice(p[i], p[(i + 1) % p.length], p.first);
  }
  return sum.abs() / 2;
}

PlanePoint polygonCentre(List<PlanePoint> p) {
  final o = p.first;
  var twice = 0.0, x = 0.0, y = 0.0;
  for (var i = 0; i < p.length; i++) {
    final a = p[i], b = p[(i + 1) % p.length], c = _twice(a, b, o);
    twice += c;
    x += (a.east + b.east - 2 * o.east) * c;
    y += (a.north + b.north - 2 * o.north) * c;
  }
  return twice.abs() < 1e-9 ? o : PlanePoint(o.east + x / (3 * twice), o.north + y / (3 * twice));
}

bool _contains(List<PlanePoint> p, PlanePoint at) {
  var inside = false;
  for (var i = 0, j = p.length - 1; i < p.length; j = i++) {
    final a = p[i], b = p[j];
    if ((a.north > at.north) != (b.north > at.north) && at.east < (b.east - a.east) * (at.north - a.north) / (b.north - a.north) + a.east) inside = !inside;
  }
  return inside;
}

/// The estate drawn from positions in metres, with north up. With [onTap] it can be moved, zoomed and tapped.
class EstateMapView extends StatefulWidget {
  const EstateMapView({super.key, required this.boundary, required this.plots, this.selected = const {}, this.only, this.near = false, this.draft = const [], this.onTap, this.label = 'Map of the land'});

  final List<PlanePoint> boundary;
  final List<MapPlot> plots;
  final Set<String> selected;

  /// Fades every plot that isn't in this state.
  final PlotState? only;

  /// Opens close to what is selected instead of on the whole land.
  final bool near;

  /// A piece that is only being tried out.
  final List<PlanePoint> draft;

  /// Called with the plot that was tapped, or null for the ground around them.
  final void Function(String? id)? onTap;
  final String label;

  @override
  State<EstateMapView> createState() => _EstateMapViewState();
}

class _EstateMapViewState extends State<EstateMapView> {
  Size _size = Size.zero;

  // Pixels per metre, and the position in the middle. Null until someone moves the map.
  double? _scale;
  PlanePoint _middle = const PlanePoint(0, 0);
  double _startScale = 1;
  late PlanePoint _grabbed;

  @override
  void didUpdateWidget(EstateMapView old) {
    super.didUpdateWidget(old);
    if (old.boundary != widget.boundary || old.near != widget.near || (widget.near && !_same(old.selected, widget.selected))) _scale = null;
  }

  static bool _same(Set<String> a, Set<String> b) => a.length == b.length && a.containsAll(b);

  (double, PlanePoint) _frame(Iterable<PlanePoint> all, double margin) {
    final e = all.map((p) => p.east), n = all.map((p) => p.north);
    final (west, east, south, north) = (e.reduce(math.min), e.reduce(math.max), n.reduce(math.min), n.reduce(math.max));
    final m = math.max(east - west, north - south) * margin;
    final scale = math.min(_size.width / math.max(east - west + 2 * m, 1), _size.height / math.max(north - south + 2 * m, 1));
    return (scale, PlanePoint((west + east) / 2, (south + north) / 2));
  }

  Iterable<PlanePoint> get _all => widget.boundary.isNotEmpty ? widget.boundary : widget.plots.expand((p) => p.corners);

  (double, PlanePoint) get _whole => _frame(_all, 0.07);

  (double, PlanePoint) get _view {
    if (_scale case final s?) return (s, _middle);
    final near = widget.near ? widget.plots.where((p) => widget.selected.contains(p.id)).expand((p) => p.corners).toList() : const <PlanePoint>[];
    if (near.isEmpty) return _whole;
    final close = _frame(near, 1.2);
    return close.$1 < _whole.$1 ? _whole : close;
  }

  PlanePoint _ground(Offset at) {
    final (s, m) = _view;
    return PlanePoint(m.east + (at.dx - _size.width / 2) / s, m.north - (at.dy - _size.height / 2) / s);
  }

  /// Puts the ground at [spot] under the finger at [at], at this scale.
  void _place(double scale, PlanePoint spot, Offset at) => setState(() {
        final least = _whole.$1;
        _scale = scale.clamp(least, least * 60);
        _middle = PlanePoint(spot.east - (at.dx - _size.width / 2) / _scale!, spot.north + (at.dy - _size.height / 2) / _scale!);
      });

  void _zoom(double by) {
    final centre = _size.center(Offset.zero), spot = _ground(centre), next = _view.$1 * by;
    next <= _whole.$1 ? setState(() {
            _scale = _whole.$1;
            _middle = _whole.$2;
          }) : _place(next, spot, centre);
  }

  void _tap(Offset at) {
    final p = _ground(at);
    widget.onTap!(widget.plots.where((plot) => _contains(plot.corners, p)).firstOrNull?.id);
  }

  @override
  Widget build(BuildContext context) => LayoutBuilder(builder: (context, box) {
        _size = box.biggest;
        if (_all.isEmpty || _size.isEmpty) return const ColoredBox(color: Palette.ground, child: SizedBox.expand());
        final (scale, middle) = _view;
        final paint = Semantics(
          label: widget.label,
          image: true,
          child: ClipRect(child: CustomPaint(size: Size.infinite, painter: _MapPainter(widget, scale, middle, live: widget.onTap != null))),
        );
        if (widget.onTap == null) return paint;
        return Stack(fit: StackFit.expand, children: [
          GestureDetector(
            behavior: HitTestBehavior.opaque,
            onTapUp: (d) => _tap(d.localPosition),
            onScaleStart: (d) {
              _startScale = _view.$1;
              _grabbed = _ground(d.localFocalPoint);
            },
            onScaleUpdate: (d) => _place(_startScale * d.scale, _grabbed, d.localFocalPoint),
            child: paint,
          ),
          Positioned(
            right: 12,
            bottom: 12,
            child: Row(spacing: 6, children: [
              MapButton(icon: Icons.remove, label: 'Zoom out', onPressed: () => _zoom(1 / 1.6)),
              MapButton(icon: Icons.add, label: 'Zoom in', onPressed: () => _zoom(1.6)),
            ]),
          ),
        ]);
      });
}

/// A square white button that sits on a map.
class MapButton extends StatelessWidget {
  const MapButton({super.key, required this.icon, required this.label, required this.onPressed});
  final IconData icon;
  final String label;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) => IconButton(
        tooltip: label,
        onPressed: onPressed,
        icon: Icon(icon, color: Palette.ink),
        style: IconButton.styleFrom(
            backgroundColor: Colors.white, minimumSize: const Size(44, 44), side: const BorderSide(color: Palette.border), shape: const RoundedRectangleBorder(borderRadius: BorderRadius.all(Radius.circular(10)))),
      );
}

/// Diagonal ink stripes over ochre, for land with late payments.
void paintStripes(Canvas canvas, Path shape, double step) {
  final box = shape.getBounds();
  canvas
    ..save()
    ..clipPath(shape);
  final stripe = Paint()
    ..color = Palette.ink
    ..strokeWidth = step * 0.28;
  for (var x = box.left - box.height; x < box.right; x += step * math.sqrt2) {
    canvas.drawLine(Offset(x, box.bottom), Offset(x + box.height, box.top), stripe);
  }
  canvas.restore();
}

Color fillOf(PlotState s) => switch (s) {
      PlotState.available => Colors.white,
      PlotState.paying || PlotState.overdue => Palette.ochre,
      PlotState.paid => Palette.plum,
      PlotState.held => const Color(0xFFB9A7C2),
      PlotState.kept => Palette.kept,
    };

class _MapPainter extends CustomPainter {
  _MapPainter(this.map, this.scale, this.middle, {required this.live});
  final EstateMapView map;
  final double scale;
  final PlanePoint middle;
  final bool live;

  static const _roadMetres = 9.0;

  @override
  void paint(Canvas canvas, Size size) {
    canvas.drawRect(Offset.zero & size, Paint()..color = Palette.ground);
    Offset at(PlanePoint p) => Offset(size.width / 2 + (p.east - middle.east) * scale, size.height / 2 - (p.north - middle.north) * scale);
    Path shape(List<PlanePoint> p) => Path()..addPolygon([for (final c in p) at(c)], true);
    Paint line(Color c, double w) => Paint()
      ..color = c
      ..style = PaintingStyle.stroke
      ..strokeWidth = w
      ..strokeJoin = StrokeJoin.round;

    final edge = map.boundary.isEmpty ? null : shape(map.boundary);
    final screen = Offset.zero & size;
    final shown = [
      for (final p in map.plots)
        if (shape(p.corners) case final s when s.getBounds().inflate(_roadMetres * scale).overlaps(screen)) (p, s),
    ];
    if (edge != null) {
      _trees(canvas, edge, map.boundary, at, screen);
      canvas.drawPath(edge, Paint()..color = Palette.land);
      // The ground between plots is road, so each plot is laid on a wide strip of it that stops at the boundary.
      canvas
        ..save()
        ..clipPath(edge);
      final road = line(Palette.road, 2 * _roadMetres * scale)..strokeJoin = StrokeJoin.miter;
      for (final (p, s) in shown) {
        if (p.area < 4000) canvas.drawPath(s, road);
      }
      canvas.restore();
    }

    for (final (p, s) in shown) {
      final faded = map.only != null && p.state != map.only;
      final fill = fillOf(p.state);
      canvas.drawPath(s, Paint()..color = faded ? Color.lerp(fill, Palette.ground, 0.8)! : fill);
      if (p.state == PlotState.overdue && !faded) paintStripes(canvas, s, math.max(5, math.sqrt(math.min(p.area, 4000)) * scale / 5));
      canvas.drawPath(s, line(const Color(0xFF5B4B63).withValues(alpha: faded ? 0.3 : 1), 1));
    }
    if (edge != null) {
      canvas.drawPath(edge, line(Palette.red, 3));
      for (final p in map.boundary) {
        canvas
          ..drawCircle(at(p), 5, Paint()..color = Colors.white)
          ..drawCircle(at(p), 5, line(Palette.red, 2));
      }
    }
    for (final (p, s) in shown) {
      if (map.selected.contains(p.id)) canvas.drawPath(s, line(Palette.red, 4));
    }
    if (map.draft.isNotEmpty) {
      final s = shape(map.draft);
      canvas
        ..drawPath(s, Paint()..color = const Color(0xFFFBE1E5))
        ..drawPath(s, line(Palette.red, 3));
    }
    for (final (p, _) in shown) {
      if (map.only == null || p.state == map.only) _label(canvas, p, at(p.centre));
    }
    _north(canvas, Offset(size.width - 20, live ? 68 : 12));
    if (live) _bar(canvas, size);
  }

  /// Trees around the land. They are only decoration, so they stand in the same places every time and never on the land.
  void _trees(Canvas canvas, Path edge, List<PlanePoint> boundary, Offset Function(PlanePoint) at, Rect screen) {
    final e = boundary.map((p) => p.east), n = boundary.map((p) => p.north);
    final (west, south) = (e.reduce(math.min), n.reduce(math.min));
    final (w, h) = (e.reduce(math.max) - west, n.reduce(math.max) - south);
    final size = math.max(w, h) / 80;
    var seed = 7;
    double next() => (seed = seed * 16807 % 2147483647) / 2147483647;
    Paint fill(int c) => Paint()..color = Color(c);
    final (shade, leaf, light) = (fill(0x382C4214), fill(0xFF6B9447), fill(0xFF86AF5E));
    for (var i = 0, planted = 0; i < 600 && planted < 110; i++) {
      final p = PlanePoint(west + w * (next() * 2.4 - 0.7), south + h * (next() * 2.4 - 0.7)), r = size * (0.7 + next() * 0.8);
      // In groves rather than spread evenly.
      if (math.sin(p.east / (12 * size)) + math.cos(p.north / (10 * size)) < -0.2) continue;
      final clear = [(0.0, 0.0), (2 * r, 0.0), (-2 * r, 0.0), (0.0, 2 * r), (0.0, -2 * r)].every((d) => !_contains(boundary, PlanePoint(p.east + d.$1, p.north + d.$2)));
      if (!clear) continue;
      planted++;
      final c = at(p), s = r * scale;
      if (!screen.inflate(s * 2).contains(c)) continue;
      canvas
        ..drawCircle(c + Offset(s * 0.35, s * 0.4), s, shade)
        ..drawCircle(c, s, leaf)
        ..drawCircle(c - Offset(s * 0.25, s * 0.28), s * 0.55, light);
    }
  }

  void _label(Canvas canvas, MapPlot p, Offset centre) {
    final font = p.font * scale;
    if (font < 7) return;
    final named = p.name.isNotEmpty && p.font * p.name.length * 0.35 < p.width;
    void write(String text, double size, double dy) {
      final style = TextStyle(fontFamily: 'Archivo', fontSize: size, fontWeight: FontWeight.w600, color: p.state == PlotState.paid ? Colors.white : Palette.ink);
      if (p.state == PlotState.overdue) {
        // A halo keeps the letters clear of the stripes.
        final halo = Paint()
          ..color = Palette.ochre
          ..style = PaintingStyle.stroke
          ..strokeWidth = size * 0.35
          ..strokeJoin = StrokeJoin.round;
        writeCentred(canvas, text, style.copyWith(color: null, foreground: halo), centre + Offset(0, dy));
      }
      writeCentred(canvas, text, style, centre + Offset(0, dy));
    }

    write(p.label, font, named ? -font * 0.35 : 0);
    if (named) write(p.name, font * 0.5, font * 0.5);
  }

  void _bar(Canvas canvas, Size size) {
    final most = 110 / scale, power = math.pow(10, (math.log(most) / math.ln10).floor()).toDouble();
    final metres = [5, 2, 1].map((n) => n * power).firstWhere((n) => n <= most);
    final left = Offset(14, size.height - 16);
    canvas.drawLine(left, left + Offset(metres * scale, 0), Paint()
      ..color = Palette.ink
      ..strokeWidth = 3);
    writeCentred(canvas, metres >= 1000 ? '${(metres / 1000).round()} km' : '${metres < 1 ? metres : metres.round()} m',
        const TextStyle(fontFamily: 'Archivo', fontSize: 13, fontWeight: FontWeight.w600, color: Palette.ink), left + Offset(metres * scale / 2, -12));
  }

  @override
  bool shouldRepaint(_MapPainter old) => true;

  @override
  SemanticsBuilderCallback get semanticsBuilder => (size) {
        final onTap = map.onTap;
        if (onTap == null) return const [];
        return [
          for (final p in map.plots)
            if (Rect.fromPoints(
              Offset(size.width / 2 + (p.centre.east - middle.east - p.width / 2) * scale, size.height / 2 - (p.centre.north - middle.north) * scale - p.width / 2 * scale),
              Offset(size.width / 2 + (p.centre.east - middle.east + p.width / 2) * scale, size.height / 2 - (p.centre.north - middle.north) * scale + p.width / 2 * scale),
            )
                case final box when box.overlaps(Offset.zero & size) && box.width > 12)
              CustomPainterSemantics(
                  rect: box,
                  properties: SemanticsProperties(
                      label: [p.label, p.name, p.state.label].where((t) => t.isNotEmpty).join(', '), button: true, selected: map.selected.contains(p.id), textDirection: TextDirection.ltr, onTap: () => onTap(p.id))),
        ];
      };

  @override
  bool shouldRebuildSemantics(_MapPainter old) => old.map.plots != map.plots || old.scale != scale || old.middle != middle || old.map.selected != map.selected;
}

void _north(Canvas canvas, Offset tip) {
  canvas.drawPath(Path()..addPolygon([tip, tip + const Offset(7, 24), tip + const Offset(0, 18), tip + const Offset(-7, 24)], true), Paint()..color = Palette.ink);
  writeCentred(canvas, 'N', const TextStyle(fontFamily: 'Archivo', fontSize: 13, fontWeight: FontWeight.w700, color: Palette.ink), tip + const Offset(0, 34));
}

void writeCentred(Canvas canvas, String text, TextStyle style, Offset centre) {
  final p = TextPainter(text: TextSpan(text: text, style: style), textDirection: TextDirection.ltr)..layout();
  p.paint(canvas, centre - Offset(p.width / 2, p.height / 2));
}

/// The boundary being measured: corners so far, the land as it was known before, and where the surveyor is now.
class SurveyMap extends StatelessWidget {
  const SurveyMap({super.key, required this.corners, this.known = const [], this.closed = false, this.here, this.accuracy, this.showSides = false});

  final List<GeoPoint> corners;
  final List<GeoPoint> known;
  final bool closed;
  final GeoPoint? here;
  final double? accuracy;
  final bool showSides;

  @override
  Widget build(BuildContext context) => Semantics(
        label: closed ? 'Measured boundary with ${corners.length} corners' : 'Corners saved so far: ${corners.length}',
        image: true,
        child: ClipRect(child: CustomPaint(size: Size.infinite, painter: _SurveyPainter(this))),
      );
}

class _SurveyPainter extends CustomPainter {
  _SurveyPainter(this.map);
  final SurveyMap map;

  @override
  void paint(Canvas canvas, Size size) {
    canvas.drawRect(Offset.zero & size, Paint()..color = Palette.ground);
    var here = map.here;
    // Far from the land, the known outline would shrink to a dot. Then only what is measured here is drawn.
    final near = here == null || map.known.isEmpty || LocalPlane([here]).project(map.known.first).distanceTo(const PlanePoint(0, 0)) < 5000;
    final known = near ? map.known : const <GeoPoint>[];
    if (map.closed) here = null;
    final all = [...map.corners, ...known, ?here];
    if (all.isEmpty) return;

    final plane = LocalPlane(all);
    final points = all.map(plane.project).toList();
    final e = points.map((p) => p.east), n = points.map((p) => p.north);
    final (west, east, south, north) = (e.reduce(math.min), e.reduce(math.max), n.reduce(math.min), n.reduce(math.max));
    // At least 10 m across, so that one corner doesn't fill the map.
    final scale = math.min((size.width - 96) / math.max(east - west, 10), (size.height - 110) / math.max(north - south, 10));
    Offset place(PlanePoint p) => Offset(size.width / 2 + (p.east - (west + east) / 2) * scale, size.height / 2 + 14 - (p.north - (south + north) / 2) * scale);
    Paint line(Color c, double w) => Paint()
      ..color = c
      ..style = PaintingStyle.stroke
      ..strokeWidth = w
      ..strokeJoin = StrokeJoin.round;

    if (known.length > 2) {
      final ghost = [for (final p in known) place(plane.project(p))];
      canvas.drawPath(Path()..addPolygon(ghost, true), Paint()..color = Palette.land);
      for (var i = 0; i < ghost.length; i++) {
        _dashes(canvas, ghost[i], ghost[(i + 1) % ghost.length], line(const Color(0xFF7D9560), 2));
      }
    }
    final corners = [for (var i = 0; i < map.corners.length; i++) place(points[i])];
    if (corners.length > 1) {
      final path = Path()..addPolygon(corners, map.closed);
      if (map.closed) canvas.drawPath(path, Paint()..color = Palette.land);
      canvas.drawPath(path, line(Palette.red, 4));
    }
    final me = here == null ? null : place(plane.project(here));
    if (me != null && corners.isNotEmpty) _dashes(canvas, corners.last, me, line(Palette.plum, 2));
    const number = TextStyle(fontFamily: 'Archivo', fontSize: 14, fontWeight: FontWeight.w700, color: Colors.white);
    if (map.showSides && corners.length > 2) {
      final middle = corners.reduce((a, b) => a + b) / corners.length.toDouble();
      for (var i = 0; i < corners.length; i++) {
        final j = (i + 1) % corners.length, half = (corners[i] + corners[j]) / 2, away = half - middle;
        if ((corners[i] - corners[j]).distance < 60 || away.distance == 0) continue;
        writeCentred(canvas, '${points[i].distanceTo(points[j]).toStringAsFixed(2)} m', number.copyWith(color: Palette.ink, fontSize: 13), half + Offset(away.dx * 32, away.dy * 16) / away.distance);
      }
    }
    for (var i = 0; i < corners.length; i++) {
      canvas.drawCircle(corners[i], 13, Paint()..color = Palette.red);
      writeCentred(canvas, '${i + 1}', number, corners[i]);
    }
    if (me != null) {
      canvas
        ..drawCircle(me, ((map.accuracy ?? 0) * scale).clamp(24, 90), Paint()..color = Palette.plum.withValues(alpha: 0.2))
        ..drawCircle(me, 12, Paint()..color = Palette.plum)
        ..drawCircle(me, 12, line(Colors.white, 2));
    }
    _north(canvas, Offset(size.width - 20, size.height - 54));
  }

  void _dashes(Canvas canvas, Offset a, Offset b, Paint paint) {
    final length = (b - a).distance;
    if (length == 0 || length > 20000) return;
    final step = (b - a) / length;
    for (var d = 0.0; d < length; d += 13) {
      canvas.drawLine(a + step * d, a + step * math.min(d + 7, length), paint);
    }
  }

  @override
  bool shouldRepaint(_SurveyPainter old) => true;
}
