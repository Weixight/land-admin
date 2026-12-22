import 'dart:math' as math;

import 'package:material_ui/material_ui.dart';

import '../api/land_models.dart';
import '../survey/area_units.dart';
import '../survey/geodesy.dart';
import '../theme.dart';

/// Draws a boundary to scale with north up: beacons, side lengths, and where the surveyor is now.
class BoundarySketch extends StatelessWidget {
  const BoundarySketch({super.key, required this.corners, this.labels = const [], this.closed = true, this.here, this.hereAccuracy, this.height = 240});

  final List<GeoPoint> corners;
  final List<String> labels;
  final bool closed;
  final GeoPoint? here;
  final double? hereAccuracy;
  final double height;

  @override
  Widget build(BuildContext context) => Semantics(
        label: 'Sketch of the boundary, ${corners.length} beacons',
        child: ClipRRect(
          borderRadius: BorderRadius.circular(12),
          child: SizedBox(
            height: height,
            width: double.infinity,
            child: CustomPaint(painter: _SketchPainter(this, Theme.of(context).colorScheme.primary, DefaultTextStyle.of(context).style.fontFamily)),
          ),
        ),
      );
}

class _SketchPainter extends CustomPainter {
  _SketchPainter(this.sketch, this.primary, this.fontFamily);
  final BoundarySketch sketch;
  final Color primary;
  final String? fontFamily;

  @override
  void paint(Canvas canvas, Size size) {
    canvas.drawRect(Offset.zero & size, Paint()..color = const Color(0xFFE8EEE9));
    final all = [...sketch.corners, ?sketch.here];
    if (all.isEmpty) return;

    final plane = LocalPlane(all);
    final points = all.map(plane.project).toList();
    final east = points.map((p) => p.east), north = points.map((p) => p.north);
    final (west, right) = (east.reduce(math.min), east.reduce(math.max));
    final (south, top) = (north.reduce(math.min), north.reduce(math.max));
    // At least 10 m across, so one beacon does not fill the sketch.
    final scale = math.min((size.width - 96) / math.max(right - west, 10), (size.height - 72) / math.max(top - south, 10));
    Offset place(PlanePoint p) => Offset(
          size.width / 2 + (p.east - (west + right) / 2) * scale,
          size.height / 2 - (p.north - (south + top) / 2) * scale,
        );

    final corners = [for (var i = 0; i < sketch.corners.length; i++) place(points[i])];
    if (corners.length > 1) {
      final path = Path()..addPolygon(corners, sketch.closed);
      if (sketch.closed) canvas.drawPath(path, Paint()..color = primary.withValues(alpha: 0.15));
      canvas.drawPath(path, Paint()
        ..color = primary
        ..style = PaintingStyle.stroke
        ..strokeWidth = 2.5
        ..strokeJoin = StrokeJoin.round);

      final middle = corners.reduce((a, b) => a + b) / corners.length.toDouble();
      for (var i = 0; i < (sketch.closed ? corners.length : corners.length - 1); i++) {
        final j = (i + 1) % corners.length;
        if ((corners[i] - corners[j]).distance < 36) continue;
        final centre = (corners[i] + corners[j]) / 2;
        final away = centre - middle;
        final nudge = away.distance == 0 ? Offset.zero : Offset(away.dx * 30, away.dy * 16) / away.distance;
        _text(canvas, size, '${points[i].distanceTo(points[j]).toStringAsFixed(2)} m', centre + nudge, 11, Palette.ink, FontWeight.w500);
      }
    }
    for (var i = 0; i < corners.length; i++) {
      canvas.drawCircle(corners[i], 6, Paint()..color = Colors.white);
      canvas.drawCircle(corners[i], 4.5, Paint()..color = Palette.beaconGold);
      canvas.drawCircle(corners[i], 6, Paint()
        ..color = Palette.ink
        ..style = PaintingStyle.stroke
        ..strokeWidth = 1.2);
      if (i < sketch.labels.length) _text(canvas, size, sketch.labels[i], corners[i] + const Offset(0, -15), 12, Palette.ink, FontWeight.w700);
    }
    if (sketch.here != null) {
      final me = place(points.last);
      const blue = Color(0xFF1D4ED8);
      canvas.drawCircle(me, ((sketch.hereAccuracy ?? 0) * scale).clamp(10, 60), Paint()..color = blue.withValues(alpha: 0.15));
      canvas.drawCircle(me, 6, Paint()..color = Colors.white);
      canvas.drawCircle(me, 4.5, Paint()..color = blue);
    }

    final tip = Offset(size.width - 20, 14);
    canvas.drawPath(Path()..addPolygon([tip, tip + const Offset(-6, 16), tip + const Offset(0, 12), tip + const Offset(6, 16)], true), Paint()..color = Palette.ink);
    _text(canvas, size, 'N', tip + const Offset(0, 25), 12, Palette.ink, FontWeight.w700);
  }

  void _text(Canvas canvas, Size size, String text, Offset centre, double fontSize, Color color, FontWeight weight) {
    final p = TextPainter(
      text: TextSpan(text: text, style: TextStyle(fontFamily: fontFamily, fontSize: fontSize, color: color, fontWeight: weight, backgroundColor: const Color(0xAAE8EEE9))),
      textDirection: TextDirection.ltr,
    )..layout();
    final at = centre - Offset(p.width / 2, p.height / 2);
    p.paint(canvas, Offset(at.dx.clamp(2, math.max(2, size.width - p.width - 2)), at.dy.clamp(2, math.max(2, size.height - p.height - 2))));
  }

  @override
  bool shouldRepaint(_SketchPainter old) => true;
}

/// One area on every basis: plots, acres, hectares and square metres.
class AreaCard extends StatelessWidget {
  const AreaCard({super.key, required this.title, required this.squareMetres, required this.plotSize, this.uncertainty, this.badge});

  final String title;
  final double squareMetres;
  final double plotSize;
  final double? uncertainty;
  final Widget? badge;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Row(children: [Expanded(child: Text(title, style: const TextStyle(color: Palette.muted))), ?badge]),
          const SizedBox(height: 4),
          Text('${formatNumber(squareMetres, 1)} m²', style: theme.textTheme.headlineSmall?.copyWith(fontWeight: FontWeight.w700)),
          if (uncertainty != null)
            Text('± ${formatNumber(uncertainty!, uncertainty! < 10 ? 1 : 0)} m²', style: const TextStyle(color: Palette.muted)),
          const SizedBox(height: 12),
          Row(children: [
            for (final u in [AreaUnit.plot, AreaUnit.acre, AreaUnit.hectare])
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(formatNumber(u.fromSquareMetres(squareMetres, plotSize), 3), style: theme.textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
                  Text(u.many, style: const TextStyle(color: Palette.muted, fontSize: 12)),
                ]),
              ),
          ]),
          const SizedBox(height: 8),
          Text('1 plot here is ${formatNumber(plotSize, 1)} m²', style: const TextStyle(color: Palette.muted, fontSize: 12)),
        ]),
      ),
    );
  }
}

class SidesTable extends StatelessWidget {
  const SidesTable(this.sides, {super.key});
  final List<SideRow> sides;

  static List<SideRow> rowsOf(BoundaryFigure f, List<String> labels) =>
      [for (final s in f.sides()) (from: labels[s.from], to: labels[s.to], metres: s.metres, bearing: s.gridBearing)];

  @override
  Widget build(BuildContext context) => FactsCard(title: 'Sides', note: 'Bearings are from UTM grid north.', rows: [
        for (final s in sides) ('${s.from} to ${s.to}', '${s.metres.toStringAsFixed(2)} m (${(s.metres / 0.3048).toStringAsFixed(1)} ft)\n${formatBearing(s.bearing)}'),
      ]);
}

/// A titled card of label and value rows.
class FactsCard extends StatelessWidget {
  const FactsCard({super.key, required this.title, required this.rows, this.note});
  final String title;
  final String? note;
  final List<(String, String)> rows;

  @override
  Widget build(BuildContext context) => Card(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(title, style: Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
            const SizedBox(height: 4),
            for (final (label, value) in rows)
              Padding(
                padding: const EdgeInsets.symmetric(vertical: 5),
                child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(label, style: const TextStyle(color: Palette.muted)),
                  const SizedBox(width: 12),
                  Expanded(child: Text(value, textAlign: TextAlign.right, style: const TextStyle(fontFeatures: [FontFeature.tabularFigures()]))),
                ]),
              ),
            if (note != null) Text(note!, style: const TextStyle(color: Palette.muted, fontSize: 12)),
          ]),
        ),
      );
}

enum Tone { good, warn, bad, info }

/// A short notice in a tinted box.
class Notice extends StatelessWidget {
  const Notice(this.text, {super.key, this.tone = Tone.info});
  final String text;
  final Tone tone;

  @override
  Widget build(BuildContext context) {
    final (color, icon) = switch (tone) {
      Tone.good => (const Color(0xFF0B6B3A), Icons.check_circle_outline),
      Tone.warn => (const Color(0xFF8A5A00), Icons.warning_amber),
      Tone.bad => (const Color(0xFFB3261E), Icons.error_outline),
      Tone.info => (const Color(0xFF1F5F8B), Icons.info_outline),
    };
    return Container(
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(color: color.withValues(alpha: 0.08), borderRadius: BorderRadius.circular(12)),
      child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Icon(icon, color: color, size: 20),
        const SizedBox(width: 10),
        Expanded(child: Text(text, style: TextStyle(color: color))),
      ]),
    );
  }
}

class Tag extends StatelessWidget {
  const Tag(this.text, {super.key, this.tone = Tone.info});
  final String text;
  final Tone tone;

  factory Tag.grade(bool isTitleGrade) => isTitleGrade ? const Tag('Title-grade', tone: Tone.good) : const Tag('Indicative', tone: Tone.warn);
  factory Tag.status(String status) => switch (status) {
        'Signed' => const Tag('Signed', tone: Tone.good),
        'Returned' => const Tag('Returned', tone: Tone.bad),
        'Superseded' => const Tag('Replaced', tone: Tone.info),
        _ => const Tag('Waiting', tone: Tone.info),
      };

  @override
  Widget build(BuildContext context) {
    final color = switch (tone) {
      Tone.good => const Color(0xFF0B6B3A),
      Tone.warn => const Color(0xFF8A5A00),
      Tone.bad => const Color(0xFFB3261E),
      Tone.info => const Color(0xFF1F5F8B),
    };
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
      decoration: BoxDecoration(color: color.withValues(alpha: 0.1), borderRadius: BorderRadius.circular(99)),
      child: Text(text, style: TextStyle(color: color, fontSize: 12, fontWeight: FontWeight.w600)),
    );
  }
}

/// A scrolling page of cards with even gaps, kept to a readable width.
class CardList extends StatelessWidget {
  const CardList({super.key, required this.children, this.onRefresh});
  final List<Widget> children;
  final Future<void> Function()? onRefresh;

  @override
  Widget build(BuildContext context) {
    final list = SafeArea(
      child: Center(
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: 720),
          child: ListView.separated(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.fromLTRB(16, 16, 16, 96),
            itemCount: children.length,
            itemBuilder: (_, i) => children[i],
            separatorBuilder: (_, _) => const SizedBox(height: 12),
          ),
        ),
      ),
    );
    return onRefresh == null ? list : RefreshIndicator(onRefresh: onRefresh!, child: list);
  }
}
