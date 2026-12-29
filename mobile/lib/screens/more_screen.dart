import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../api/models.dart';
import '../state/session.dart';
import '../theme.dart';
import '../widgets/ui.dart';

/// Everything that has no tab of its own, and what only the web app does.
class MoreScreen extends StatefulWidget {
  const MoreScreen({super.key});

  @override
  State<MoreScreen> createState() => _MoreScreenState();
}

class _MoreScreenState extends State<MoreScreen> {
  int _late = 0;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    if (!(context.read<Session>().workspace?.hasAnyRole(Roles.seesSales) ?? false)) return;
    try {
      final work = await context.read<ApiClient>().work();
      if (mounted) setState(() => _late = work.overdue);
    } on ApiException {
      // Only the count is missing. The page it counts says what went wrong.
    }
  }

  @override
  Widget build(BuildContext context) {
    final workspace = context.watch<Session>().workspace;
    final seesSales = workspace?.hasAnyRole(Roles.seesSales) ?? false;
    Widget row(IconData icon, Hue hue, String title, String path, {Widget? trailing}) =>
        OpenRow(key: Key('more-${path.split('/').last}'), leading: IconTile(icon, hue), title: title, trailing: trailing, onTap: () => context.go(path));
    Widget web(IconData icon, String title) => Padding(
          padding: const EdgeInsets.symmetric(vertical: 8),
          child: Row(spacing: 12, children: [IconTile(icon, Hue.slate), Expanded(child: Text(title))]),
        );
    return Scaffold(
      body: PageBody(onRefresh: _load, children: [
        const Text('Everything else', style: Type.h1),
        if (seesSales)
          Panel([
            const Text('Sales', style: Type.h3),
            row(Icons.people_outline, Hue.plum, 'Subscribers', '/more/subscribers'),
            row(Icons.assignment_outlined, Hue.plum, 'Allocations', '/more/allocations'),
            row(Icons.schedule, Hue.red, 'Overdue', '/more/overdue', trailing: _late > 0 ? Pill('$_late', Hue.red) : null),
          ]),
        Panel([
          const Text('Company', style: Type.h3),
          if (workspace?.hasRole(Roles.administrator) ?? false) row(Icons.badge_outlined, Hue.slate, 'Team and roles', '/more/team'),
          row(Icons.verified_user_outlined, Hue.slate, 'Your account', '/more/account'),
          OpenRow(leading: const IconTile(Icons.place_outlined, Hue.land), title: 'My own land', about: 'Land an estate holds for you', onTap: () => context.push('/my-land')),
          OpenRow(key: const Key('sign-out'), leading: const IconTile(Icons.logout, Hue.slate), title: 'Sign out', trailing: const SizedBox.shrink(), onTap: context.read<ApiClient>().logout),
        ]),
        Panel([
          const Text('On the web app', style: Type.h3),
          const Text('This work needs a bigger screen. Sign in there with the same email.', style: Type.mute),
          web(Icons.grid_on, 'Divide land into plots and roads'),
          web(Icons.description_outlined, 'Type in the bearings or coordinates of a plan'),
          web(Icons.receipt_long_outlined, 'Print letters and receipts'),
          web(Icons.bar_chart, 'Read reports and the activity log'),
          web(Icons.edit_outlined, 'Cancel a payment or an allocation'),
        ]),
      ]),
    );
  }
}

/// The person's details, their phone number, and which company they are working in.
class AccountScreen extends StatelessWidget {
  const AccountScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final session = context.watch<Session>(), user = session.auth?.user, here = session.workspace;
    if (user == null) return const Scaffold();
    return Scaffold(
      body: PageBody(back: 'Everything else', onBack: () => context.go('/more'), children: [
        Row(spacing: 14, children: [Avatar(user.fullName, size: 56), Expanded(child: Text(user.fullName, style: Type.h1))]),
        Facts([
          ('Email', user.email),
          ('Phone', user.phoneNumber ?? 'Not given'),
          if (here != null) ('Role here', here.roles.where(Roles.staff.contains).map(Roles.label).join(', ')),
        ]),
        if (!user.phoneConfirmed)
          Panel(gap: 10, [
            const Text('Confirm your phone number', style: Type.h3),
            const Text('It proves the number is yours, so that your own land can be shown to you.'),
            FilledButton(onPressed: () => context.push('/verify-phone'), child: const Text('Confirm my number')),
          ]),
        if (session.estates.length > 1)
          Panel([
            const Text('Companies', style: Type.h3),
            for (final w in session.estates)
              OpenRow(
                leading: Avatar(w.tenant.name),
                title: w.tenant.name,
                about: w.tenant.slug == here?.tenant.slug ? 'Working here now' : null,
                onTap: () async {
                  final router = GoRouter.of(context);
                  await session.selectWorkspace(w);
                  router.go('/');
                },
              ),
          ]),
      ]),
    );
  }
}
