import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../theme.dart';
import '../widgets/ui.dart';

class LoginScreen extends StatefulWidget {
  const LoginScreen({super.key});

  @override
  State<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends State<LoginScreen> {
  final _email = TextEditingController();
  final _password = TextEditingController();
  bool _busy = false;
  String? _error, _company;

  @override
  void initState() {
    super.initState();
    _nameCompany();
  }

  /// Signing in works without the name, so a failure here is not worth a message.
  Future<void> _nameCompany() async {
    try {
      final name = await context.read<ApiClient>().companyName();
      if (mounted) setState(() => _company = name);
    } on ApiException {
      return;
    }
  }

  Future<void> _signIn() async {
    if (_email.text.trim().isEmpty || _password.text.isEmpty) return setState(() => _error = 'Enter your email and password.');
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await context.read<ApiClient>().login(_email.text.trim(), _password.text);
      // The router moves on when the session changes.
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  void dispose() {
    _email.dispose();
    _password.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    const label = TextStyle(color: Colors.white, fontSize: 15, fontWeight: FontWeight.w600);
    return Scaffold(
      backgroundColor: Palette.plumDeep,
      body: LayoutBuilder(
        builder: (context, box) => SingleChildScrollView(
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            SizedBox(height: (box.maxHeight * 0.36).clamp(150, 330), child: const PlotArt()),
            Center(
              child: ConstrainedBox(
                constraints: const BoxConstraints(maxWidth: 440),
                child: Padding(
                  padding: const EdgeInsets.fromLTRB(24, 26, 24, 24),
                  child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 14, children: [
                    Row(spacing: 12, children: [const Mark(size: 34), Expanded(child: Text(_company ?? 'Land Admin', style: Type.h1.copyWith(color: Colors.white)))]),
                    const Text('Land, subscribers and payments, on the site and in the office.', style: TextStyle(color: Color(0xFFDCCBE4))),
                    const Text('Email', style: label),
                    Semantics(label: 'Email', child: TextField(key: const Key('email'), controller: _email, keyboardType: TextInputType.emailAddress, autofillHints: const [AutofillHints.email])),
                    const Text('Password', style: label),
                    Semantics(
                        label: 'Password',
                        child: TextField(key: const Key('password'), controller: _password, obscureText: true, autofillHints: const [AutofillHints.password], onSubmitted: (_) => _signIn())),
                    if (_error != null) Notice(_error!, tone: Tone.bad),
                    FilledButton(
                      key: const Key('sign-in'),
                      style: FilledButton.styleFrom(backgroundColor: Palette.ochre, foregroundColor: Palette.ink),
                      onPressed: _busy ? null : _signIn,
                      child: Text(_busy ? 'Signing in' : 'Sign in'),
                    ),
                    OutlinedButton(
                      style: OutlinedButton.styleFrom(backgroundColor: Palette.plum, foregroundColor: Colors.white, side: const BorderSide(color: Color(0xFF9A7DA8)), minimumSize: const Size.fromHeight(52)),
                      onPressed: () => context.push('/register'),
                      child: const Text('Create an account'),
                    ),
                  ]),
                ),
              ),
            ),
          ]),
        ),
      ),
    );
  }
}

/// Plots divided by roads, with one marked out in red.
class PlotArt extends StatelessWidget {
  const PlotArt({super.key});
  @override
  Widget build(BuildContext context) => const ExcludeSemantics(child: ClipRect(child: CustomPaint(painter: _PlotArtPainter())));
}

class _PlotArtPainter extends CustomPainter {
  const _PlotArtPainter();
  static const _fills = [Palette.plum, Palette.ochre, Colors.white, Palette.plum, Colors.white];

  @override
  void paint(Canvas canvas, Size size) {
    canvas.drawRect(Offset.zero & size, Paint()..color = Palette.ground);
    final k = size.width / 390 > size.height / 330 ? size.width / 390 : size.height / 330;
    canvas
      ..translate(size.width / 2, size.height / 2)
      ..scale(k)
      ..rotate(-0.157)
      ..translate(-195, -165)
      ..drawPath(Path()..addPolygon(const [Offset(-80, -20), Offset(460, -90), Offset(480, 340), Offset(-60, 360)], true), Paint()..color = Palette.road);
    Paint line(Color c, double w) => Paint()
      ..color = c
      ..style = PaintingStyle.stroke
      ..strokeWidth = w;
    for (var c = 0; c < 9; c++) {
      for (var r = 0; r < 4; r++) {
        final plot = Rect.fromLTWH(-70 + c * 58, -80 + r * 92 + (r > 1 ? 8 : -24), 58, 92);
        canvas
          ..drawRect(plot, Paint()..color = _fills[(c * 3 + r * 2) % 5])
          ..drawRect(plot, line(const Color(0xFF5B4B63), 1.5));
      }
    }
    const chosen = Rect.fromLTWH(162, 112, 58, 92);
    canvas
      ..drawRect(chosen, Paint()..color = Colors.white)
      ..drawRect(chosen, line(Palette.red, 6));
  }

  @override
  bool shouldRepaint(_PlotArtPainter old) => false;
}
