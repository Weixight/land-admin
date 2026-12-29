import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../api/models.dart';
import '../state/session.dart';
import '../theme.dart';
import '../widgets/ui.dart';

/// Finds out where the signed-in person belongs: their estate's land, or their own.
class StartScreen extends StatefulWidget {
  const StartScreen({super.key});

  @override
  State<StartScreen> createState() => _StartScreenState();
}

class _StartScreenState extends State<StartScreen> {
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final session = context.read<Session>();
    setState(() => _error = null);
    try {
      final estates = (await context.read<ApiClient>().workspaces()).where((w) => w.isEstateStaff).toList();
      await session.useEstates(estates);
    } on ApiException catch (e) {
      if (!session.isSignedIn || !mounted) return;
      // Out on the land there is often no network. The last estate is still good to work in.
      if (!e.isOffline || session.workspace == null) return setState(() => _error = e.message);
    }
    if (mounted) context.go(session.workspace == null ? '/my-land' : '/home');
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        body: _error == null
            ? const Center(child: CircularProgressIndicator())
            : PageBody(children: [
                Problem(_error),
                FilledButton(onPressed: _load, child: const Text('Try again')),
                OutlinedButton(onPressed: context.read<ApiClient>().logout, child: const Text('Sign out')),
              ]),
      );
}

/// The tabs. Staff who don't sell have no Payments.
class EstateShell extends StatelessWidget {
  const EstateShell(this.shell, {super.key});
  final StatefulNavigationShell shell;

  static const _payments = 3;
  static const _tabs = [
    ('Home', Icons.home_outlined),
    ('Land', Icons.map_outlined),
    ('Survey', Icons.gps_fixed),
    ('Payments', Icons.payments_outlined),
    ('More', Icons.grid_view_outlined),
  ];

  @override
  Widget build(BuildContext context) {
    final seesSales = context.watch<Session>().workspace?.hasAnyRole(Roles.seesSales) ?? false;
    return Scaffold(
      body: shell,
      bottomNavigationBar: DecoratedBox(
        decoration: const BoxDecoration(color: Colors.white, border: Border(top: BorderSide(color: Palette.line))),
        child: SafeArea(
          top: false,
          child: Padding(
            padding: const EdgeInsets.fromLTRB(6, 6, 6, 6),
            child: Row(children: [
              for (final (i, (name, icon)) in _tabs.indexed)
                if (seesSales || i != _payments)
                Expanded(
                  child: Semantics(
                    selected: shell.currentIndex == i,
                    button: true,
                    child: Material(
                      color: shell.currentIndex == i ? Palette.plumSoft : Colors.white,
                      borderRadius: BorderRadius.circular(12),
                      child: InkWell(
                        key: Key('tab-$i'),
                        borderRadius: BorderRadius.circular(12),
                        onTap: () => shell.goBranch(i, initialLocation: i == shell.currentIndex),
                        child: Padding(
                          padding: const EdgeInsets.symmetric(vertical: 7),
                          child: Column(mainAxisSize: MainAxisSize.min, spacing: 3, children: [
                            Icon(icon, color: shell.currentIndex == i ? Palette.plum : Palette.mute),
                            FittedBox(
                                fit: BoxFit.scaleDown,
                                child: Text(name, style: TextStyle(fontSize: 13, fontWeight: FontWeight.w600, color: shell.currentIndex == i ? Palette.plum : Palette.mute))),
                          ]),
                        ),
                      ),
                    ),
                  ),
                ),
            ]),
          ),
        ),
      ),
    );
  }
}
