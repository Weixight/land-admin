import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../api/plot_state.dart';
import '../format.dart';
import '../theme.dart';
import 'estate_map.dart';

/// A scrolling page with its title, kept to a readable width. [bottom] stays in view.
class PageBody extends StatelessWidget {
  const PageBody({super.key, required this.children, this.back, this.onBack, this.bottom, this.onRefresh, this.gap = 14});

  /// Where the link at the top goes back to, such as "Back to survey".
  final String? back;
  final VoidCallback? onBack;
  final List<Widget> children;
  final Widget? bottom;
  final Future<void> Function()? onRefresh;
  final double gap;

  @override
  Widget build(BuildContext context) {
    final items = [
      if (back != null) Align(alignment: Alignment.centerLeft, child: BackLink(back!, onPressed: onBack)),
      // An empty message would still take a gap.
      for (final c in children)
        if (c is! Problem || c.message != null) c,
    ];
    final list = ListView.separated(
      physics: const AlwaysScrollableScrollPhysics(),
      padding: EdgeInsets.fromLTRB(16, back == null ? 20 : 6, 16, 24),
      itemCount: items.length,
      itemBuilder: (_, i) => items[i],
      separatorBuilder: (_, _) => SizedBox(height: gap),
    );
    return SafeArea(
      child: Center(
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: 640),
          child: Column(children: [
            Expanded(child: onRefresh == null ? list : RefreshIndicator(onRefresh: onRefresh!, child: list)),
            if (bottom != null) Padding(padding: const EdgeInsets.fromLTRB(16, 8, 16, 16), child: bottom),
          ]),
        ),
      ),
    );
  }
}

class BackLink extends StatelessWidget {
  const BackLink(this.text, {super.key, this.onPressed});
  final String text;
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) => TextButton.icon(
        onPressed: onPressed ?? () => context.canPop() ? context.pop() : context.go('/'),
        style: TextButton.styleFrom(padding: const EdgeInsets.only(right: 12)),
        icon: const Icon(Icons.arrow_back, size: 20),
        label: Text(text),
      );
}

/// A field with its label above it, as on the web.
class Labelled extends StatelessWidget {
  const Labelled(this.label, {super.key, required this.child, this.hint});
  final String label;
  final String? hint;
  final Widget child;

  @override
  Widget build(BuildContext context) => MergeSemantics(
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 6, children: [
          Text.rich(TextSpan(text: label, style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w600), children: [
            if (hint != null) TextSpan(text: ' $hint', style: const TextStyle(fontWeight: FontWeight.w400, color: Palette.mute)),
          ])),
          child,
        ]),
      );
}

class Field extends StatelessWidget {
  const Field(this.label, this.controller, {super.key, this.hint, this.keyboard, this.onChanged, this.secret = false, this.onSubmitted, this.fill, this.lines = 1});
  final String label;
  final String? hint;
  final TextEditingController controller;
  final TextInputType? keyboard;
  final ValueChanged<String>? onChanged, onSubmitted;
  final bool secret;
  final Iterable<String>? fill;
  final int lines;

  static const decimal = TextInputType.numberWithOptions(decimal: true);

  @override
  Widget build(BuildContext context) => Labelled(label,
      hint: hint,
      child: TextField(
          controller: controller, keyboardType: keyboard, onChanged: onChanged, onSubmitted: onSubmitted, obscureText: secret, autofillHints: fill, maxLines: lines, autocorrect: keyboard == null && !secret));
}

/// Two fields beside each other.
class Pair extends StatelessWidget {
  const Pair(this.a, this.b, {super.key});
  final Widget a, b;
  @override
  Widget build(BuildContext context) => Row(crossAxisAlignment: CrossAxisAlignment.end, spacing: 10, children: [Expanded(child: a), Expanded(child: b)]);
}

class Pick<T> extends StatelessWidget {
  const Pick(this.label, {super.key, required this.value, required this.options, required this.onChanged, this.hint});
  final String label;
  final String? hint;
  final T? value;
  final Map<T, String> options;
  final ValueChanged<T?> onChanged;

  @override
  Widget build(BuildContext context) => Labelled(label,
      child: DropdownButtonFormField<T>(
        key: ValueKey((label, value, options.length)),
        initialValue: value,
        isExpanded: true,
        hint: hint == null ? null : Text(hint!),
        items: [for (final o in options.entries) DropdownMenuItem(value: o.key, child: Text(o.value, overflow: TextOverflow.ellipsis))],
        onChanged: onChanged,
      ));
}

/// A row of choices where one is pressed.
class Choices<T> extends StatelessWidget {
  const Choices({super.key, required this.value, required this.options, required this.onChanged});
  final T value;
  final Map<T, String> options;
  final ValueChanged<T> onChanged;

  @override
  Widget build(BuildContext context) => IntrinsicHeight(
        child: Row(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 6, children: [
          for (final o in options.entries)
            Expanded(
              child: Semantics(
                selected: o.key == value,
                child: OutlinedButton(
                  onPressed: () => onChanged(o.key),
                  style: OutlinedButton.styleFrom(
                    backgroundColor: o.key == value ? Palette.plumSoft : Colors.white,
                    foregroundColor: Palette.ink,
                    side: BorderSide(color: o.key == value ? Palette.plum : const Color(0xFFB5AAB9)),
                    padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 8),
                    textStyle: const TextStyle(fontFamily: 'Archivo', fontSize: 15, fontWeight: FontWeight.w600, height: 1.2),
                  ),
                  child: Text(o.value, textAlign: TextAlign.center),
                ),
              ),
            ),
        ]),
      );
}

/// The little square that shows a plot's colour.
class StateDot extends StatelessWidget {
  const StateDot(this.state, {super.key});
  final PlotState state;
  @override
  Widget build(BuildContext context) => CustomPaint(size: const Size.square(16), painter: _DotPainter(state));
}

class _DotPainter extends CustomPainter {
  _DotPainter(this.state);
  final PlotState state;
  @override
  void paint(Canvas canvas, Size size) {
    final path = Path()..addRRect(RRect.fromRectAndRadius(Offset.zero & size, const Radius.circular(3)));
    canvas.drawPath(path, Paint()..color = fillOf(state));
    if (state == PlotState.overdue) paintStripes(canvas, path, 5);
    canvas.drawPath(path, Paint()
      ..color = Palette.ink
      ..style = PaintingStyle.stroke
      ..strokeWidth = 1.2);
  }

  @override
  bool shouldRepaint(_DotPainter old) => old.state != state;
}

class StateLabel extends StatelessWidget {
  const StateLabel(this.state, {super.key});
  final PlotState state;
  @override
  Widget build(BuildContext context) => Row(mainAxisSize: MainAxisSize.min, spacing: 8, children: [StateDot(state), Text(state.label, style: Type.bold)]);
}

/// A name on the left and its value on the right, over a thin line.
class Fact extends StatelessWidget {
  const Fact(this.name, this.value, {super.key, this.last = false});
  final bool last;
  final String name, value;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.symmetric(vertical: 10),
        decoration: BoxDecoration(border: last ? null : const Border(bottom: BorderSide(color: Palette.line))),
        child: Row(crossAxisAlignment: CrossAxisAlignment.start, spacing: 16, children: [
          Expanded(flex: 2, child: Text(name)),
          Expanded(flex: 3, child: Text(value, textAlign: TextAlign.right, style: Type.bold.copyWith(fontFeatures: const [FontFeature.tabularFigures()]))),
        ]),
      );
}

/// A titled group of facts.
class Facts extends StatelessWidget {
  const Facts(this.rows, {super.key, this.title, this.note, this.bare = false});

  /// Without its own card, for when it is already on one.
  final bool bare;
  final String? title, note;
  final List<(String, String)> rows;

  @override
  Widget build(BuildContext context) {
    final all = [
      if (title != null) Text(title!, style: Type.h3),
      for (final (i, (name, value)) in rows.indexed) Fact(name, value, last: i == rows.length - 1),
      if (note != null) Padding(padding: const EdgeInsets.only(top: 8), child: Text(note!, style: Type.small)),
    ];
    return bare ? Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: all) : Panel(all);
  }
}

/// A row that opens something.
class OpenRow extends StatelessWidget {
  const OpenRow({super.key, required this.title, this.about, this.leading, this.trailing, required this.onTap});
  final String title;
  final String? about;
  final Widget? leading, trailing;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) => InkWell(
        onTap: onTap,
        child: Container(
          constraints: const BoxConstraints(minHeight: 64),
          padding: const EdgeInsets.symmetric(vertical: 10),
          decoration: const BoxDecoration(border: Border(bottom: BorderSide(color: Palette.line))),
          child: Row(spacing: 12, children: [
            ?leading,
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisAlignment: MainAxisAlignment.center, mainAxisSize: MainAxisSize.min, children: [
                Text(title, style: Type.bold),
                if (about != null) Text(about!, style: Type.mute),
              ]),
            ),
            trailing ?? const Icon(Icons.chevron_right, color: Palette.ink),
          ]),
        ),
      );
}

/// How much of the price is paid.
class PaidBar extends StatelessWidget {
  const PaidBar(this.share, {super.key, required this.paid, required this.left, this.onPlum = false});
  final double share;
  final String paid, left;
  final bool onPlum;

  @override
  Widget build(BuildContext context) => Column(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 6, children: [
        ClipRRect(
          borderRadius: BorderRadius.circular(5),
          child: LinearProgressIndicator(
              value: share, minHeight: 10, color: onPlum ? Palette.ochre : Palette.plum, backgroundColor: onPlum ? Palette.plumLit : const Color(0xFFE8E3EA)),
        ),
        Wrap(alignment: WrapAlignment.spaceBetween, spacing: 12, children: [Text('$paid paid'), Text('$left left')]),
      ]);
}

/// A white card on the page's soft ground.
class Panel extends StatelessWidget {
  const Panel(this.children, {super.key, this.gap = 0, this.padding = const EdgeInsets.fromLTRB(16, 14, 16, 14)});
  final List<Widget> children;
  final double gap;
  final EdgeInsets padding;

  @override
  Widget build(BuildContext context) => DecoratedBox(
        decoration: BoxDecoration(
          color: Colors.white,
          borderRadius: BorderRadius.circular(14),
          boxShadow: const [BoxShadow(color: Color(0x143A1F47), blurRadius: 10, offset: Offset(0, 2))],
        ),
        child: Material(
          type: MaterialType.transparency,
          child: Padding(padding: padding, child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: gap, children: children)),
        ),
      );
}

/// Someone's initials in their colour.
class Avatar extends StatelessWidget {
  const Avatar(this.name, {super.key, this.size = 40});
  final String name;
  final double size;

  @override
  Widget build(BuildContext context) {
    final hue = Hue.of(name);
    return ExcludeSemantics(
      child: Container(
        width: size,
        height: size,
        alignment: Alignment.center,
        decoration: BoxDecoration(color: hue.fill, shape: BoxShape.circle),
        child: Text(initials(name), textScaler: TextScaler.noScaling, style: TextStyle(color: hue.ink, fontSize: size * 0.36, fontWeight: FontWeight.w700)),
      ),
    );
  }
}

class IconTile extends StatelessWidget {
  const IconTile(this.icon, this.hue, {super.key, this.size = 40});
  final IconData icon;
  final Hue hue;
  final double size;

  @override
  Widget build(BuildContext context) => Container(
        width: size,
        height: size,
        decoration: BoxDecoration(color: hue.fill, borderRadius: BorderRadius.circular(size * 0.28)),
        child: Icon(icon, color: hue.ink, size: size * 0.52),
      );
}

/// A short label, such as Waiting.
class Pill extends StatelessWidget {
  const Pill(this.text, this.hue, {super.key});
  final String text;
  final Hue hue;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
        decoration: BoxDecoration(color: hue.fill, borderRadius: BorderRadius.circular(99)),
        child: Text(text, style: TextStyle(color: hue.ink, fontSize: 13, fontWeight: FontWeight.w600)),
      );
}

enum Tone { good, warn, bad, info }

/// A sentence that needs to be noticed.
class Notice extends StatelessWidget {
  const Notice(this.text, {super.key, this.tone = Tone.info});
  final String text;
  final Tone tone;

  @override
  Widget build(BuildContext context) {
    final (fill, ink) = switch (tone) {
      Tone.good => (Hue.land.fill, Palette.good),
      Tone.warn => (const Color(0xFFFDF1DA), Palette.ink),
      Tone.bad => (Hue.red.fill, Palette.error),
      Tone.info => (Colors.white, Palette.ink),
    };
    return Semantics(
      liveRegion: tone == Tone.bad,
      child: Container(
        width: double.infinity,
        padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
        decoration: BoxDecoration(color: fill, borderRadius: BorderRadius.circular(12)),
        child: Text(text, style: TextStyle(color: ink, fontWeight: FontWeight.w600)),
      ),
    );
  }
}

class Problem extends StatelessWidget {
  const Problem(this.message, {super.key});
  final String? message;
  @override
  Widget build(BuildContext context) => message == null
      ? const SizedBox.shrink()
      : Semantics(liveRegion: true, child: Text(message!, style: const TextStyle(color: Palette.error, fontWeight: FontWeight.w600)));
}

/// The estate's mark: a plot plan inside a boundary.
class Mark extends StatelessWidget {
  const Mark({super.key, this.size = 30, this.color = Colors.white});
  final double size;
  final Color color;
  @override
  Widget build(BuildContext context) => CustomPaint(size: Size.square(size), painter: _MarkPainter(color));
}

class _MarkPainter extends CustomPainter {
  _MarkPainter(this.color);
  final Color color;
  @override
  void paint(Canvas canvas, Size size) {
    final k = size.width / 30;
    Offset at(double x, double y) => Offset(x * k, y * k);
    Paint line(Color c) => Paint()
      ..color = c
      ..style = PaintingStyle.stroke
      ..strokeWidth = 2 * k
      ..strokeJoin = StrokeJoin.miter;
    canvas
      ..drawLine(at(13.5, 4.5), at(16.5, 25), line(Palette.ochre))
      ..drawLine(at(4.5, 16), at(25.5, 12.5), line(Palette.ochre))
      ..drawPath(Path()..addPolygon([at(3, 6), at(24, 3), at(27, 23), at(6, 27)], true), line(color));
  }

  @override
  bool shouldRepaint(_MarkPainter old) => old.color != color;
}

void say(BuildContext context, String message) => ScaffoldMessenger.of(context)
  ..hideCurrentSnackBar()
  ..showSnackBar(SnackBar(content: Text(message)));

/// Asks before something that can't be undone.
Future<bool> confirm(BuildContext context, {required String title, required String about, required String yes, String no = 'Keep it'}) async =>
    await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text(title, style: Type.h2),
        content: Text(about),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: Text(no)),
          TextButton(onPressed: () => Navigator.pop(context, true), child: Text(yes)),
        ],
      ),
    ) ??
    false;
