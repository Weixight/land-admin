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
    if (mounted) context.go(session.workspace == null ? '/my-land' : '/land');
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

/// The four tabs. Staff who don't sell see only Land and Survey.
class EstateShell extends StatelessWidget {
  const EstateShell(this.shell, {super.key});
  final StatefulNavigationShell shell;

  static const _tabs = [
    ('Land', Icons.map_outlined),
    ('Survey', Icons.gps_fixed),
    ('Payments', Icons.receipt_long_outlined),
    ('Subscribers', Icons.people_outline),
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
            padding: const EdgeInsets.fromLTRB(8, 6, 8, 6),
            child: Row(children: [
              for (final (i, (name, icon)) in _tabs.take(seesSales ? 4 : 2).indexed)
                Expanded(
                  child: Semantics(
                    selected: shell.currentIndex == i,
                    button: true,
                    child: Material(
                      color: shell.currentIndex == i ? Palette.plumSoft : Colors.white,
                      borderRadius: BorderRadius.circular(8),
                      child: InkWell(
                        key: Key('tab-$i'),
                        borderRadius: BorderRadius.circular(8),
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

/// Which estate to work in, the person's own land, the team, and signing out.
Future<void> showAccount(BuildContext context) {
  final session = context.read<Session>();
  final router = GoRouter.of(context);
  final api = context.read<ApiClient>();
  final user = session.auth!.user;
  return showModalBottomSheet<void>(
    context: context,
    useSafeArea: true,
    isScrollControlled: true,
    builder: (sheet) {
      void go(String path) {
        Navigator.pop(sheet);
        router.push(path);
      }

      return SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(20, 24, 20, 20),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, mainAxisSize: MainAxisSize.min, children: [
          Text(user.fullName, style: Type.h2),
          Text(user.email, style: Type.mute),
          const SizedBox(height: 12),
          if (session.estates.length > 1)
            for (final w in session.estates)
              OpenRow(
                title: w.tenant.name,
                about: w.tenant.slug == session.workspace?.tenant.slug ? 'Working here now' : null,
                onTap: () async {
                  Navigator.pop(sheet);
                  await session.selectWorkspace(w);
                  router.go('/');
                },
              ),
          if (session.workspace?.hasRole(Roles.administrator) ?? false) OpenRow(title: 'Team and roles', onTap: () => go('/team')),
          OpenRow(title: 'My own land', about: 'Land an estate holds for you', onTap: () => go('/my-land')),
          const SizedBox(height: 16),
          OutlinedButton(
              key: const Key('sign-out'),
              onPressed: () {
                Navigator.pop(sheet);
                api.logout();
              },
              child: const Text('Sign out')),
        ]),
      );
    },
  );
}
