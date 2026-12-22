import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../api/models.dart';
import '../state/session.dart';
import '../theme.dart';

/// Home, with the workspace switch: the state ministry, or a private estate the person buys from.
class HomeScreen extends StatefulWidget {
  const HomeScreen({super.key});

  @override
  State<HomeScreen> createState() => _HomeScreenState();
}

class _HomeScreenState extends State<HomeScreen> {
  List<Workspace>? _workspaces;
  List<Tenant> _others = const [];
  String? _error;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final api = context.read<ApiClient>();
    final session = context.read<Session>();
    setState(() => _error = null);
    try {
      final workspaces = await api.workspaces();
      final tenants = await api.tenants();
      final current = workspaces.where((w) => w.tenant.slug == session.workspace?.tenant.slug).firstOrNull ?? workspaces.firstOrNull;
      await session.selectWorkspace(current);
      if (!mounted) return;
      setState(() {
        _workspaces = workspaces;
        _others = tenants.where((t) => workspaces.every((w) => w.tenant.id != t.id)).toList();
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _join(Tenant tenant) async {
    setState(() => _busy = true);
    try {
      await context.read<ApiClient>().join(tenant.slug, Roles.citizen);
      if (!mounted) return;
      await context.read<Session>().selectWorkspace(Workspace(tenant: tenant, roles: const [Roles.citizen]));
      await _load();
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final session = context.watch<Session>();
    final user = session.auth?.user;
    final current = session.workspace;
    final theme = Theme.of(context);

    return Scaffold(
      appBar: AppBar(
        title: Text(current?.tenant.branding.appName ?? 'LAND ADMIN', style: const TextStyle(letterSpacing: 1.5, fontWeight: FontWeight.w700)),
        actions: [
          if (current?.hasRole(Roles.administrator) ?? false)
            IconButton(tooltip: 'Team and roles', icon: const Icon(Icons.people_outline), onPressed: () => context.push('/team')),
          IconButton(tooltip: 'Sign out', icon: const Icon(Icons.logout), onPressed: () => context.read<ApiClient>().logout()),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: _load,
        child: Center(
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 720),
            child: ListView(
              padding: const EdgeInsets.all(20),
              children: [
                Text('Welcome, ${user?.firstName ?? ''}', style: theme.textTheme.headlineSmall?.copyWith(fontWeight: FontWeight.w700)),
                const SizedBox(height: 16),
                if (user != null && user.phoneNumber != null && !user.phoneConfirmed) _ConfirmPhoneCard(onTap: () => context.push('/verify-phone')),
                if (_error != null)
                  Padding(padding: const EdgeInsets.only(bottom: 12), child: Text(_error!, style: TextStyle(color: theme.colorScheme.error))),
                if (_workspaces == null && _error == null) const LinearProgressIndicator(),
                if (_workspaces != null && _workspaces!.isNotEmpty) ...[
                  Text('Workspace', style: theme.textTheme.titleMedium),
                  const SizedBox(height: 8),
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      for (final w in _workspaces!)
                        ChoiceChip(
                          label: Text(w.tenant.name),
                          selected: w.tenant.slug == current?.tenant.slug,
                          onSelected: (_) => context.read<Session>().selectWorkspace(w),
                        ),
                    ],
                  ),
                  const SizedBox(height: 12),
                  if (current != null) _WorkspaceCard(workspace: current),
                  if (current?.hasAnyRole(Roles.viewsLand) ?? false)
                    Padding(
                      padding: const EdgeInsets.only(top: 8),
                      child: Card(
                        child: ListTile(
                          key: const Key('open-land'),
                          leading: const Icon(Icons.square_foot),
                          title: const Text('Land and surveys'),
                          subtitle: const Text('Measure a whole land or an allotment, by plot, acre or hectare'),
                          trailing: const Icon(Icons.chevron_right),
                          onTap: () => context.push('/land'),
                        ),
                      ),
                    ),
                ],
                if (_workspaces != null && _workspaces!.isEmpty)
                  const Text('You have not joined a ministry or estate yet. Join one below to search its land, apply and pay, or buy a plot.'),
                if (_others.isNotEmpty) ...[
                  const SizedBox(height: 24),
                  Text('Join a ministry or estate', style: theme.textTheme.titleMedium),
                  const SizedBox(height: 8),
                  for (final t in _others)
                    Padding(
                      padding: const EdgeInsets.only(bottom: 8),
                      child: Card(
                        child: ListTile(
                          leading: _Seal(tenant: t),
                          title: Text(t.name),
                          subtitle: Text('${t.kindLabel} · ${t.branding.tagline}'),
                          trailing: OutlinedButton(onPressed: _busy ? null : () => _join(t), child: const Text('Join')),
                        ),
                      ),
                    ),
                ],
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _WorkspaceCard extends StatelessWidget {
  const _WorkspaceCard({required this.workspace});
  final Workspace workspace;

  @override
  Widget build(BuildContext context) {
    final t = workspace.tenant;
    final theme = Theme.of(context);
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            _Seal(tenant: t, size: 48),
            const SizedBox(width: 16),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(t.name, style: theme.textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
                  Text(t.kindLabel, style: TextStyle(color: Palette.muted)),
                  const SizedBox(height: 8),
                  Text(t.branding.tagline),
                  const SizedBox(height: 8),
                  Wrap(spacing: 6, children: [for (final r in workspace.roles) Chip(label: Text(Roles.label(r)))]),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _Seal extends StatelessWidget {
  const _Seal({required this.tenant, this.size = 40});
  final Tenant tenant;
  final double size;

  @override
  Widget build(BuildContext context) => CircleAvatar(
        radius: size / 2,
        backgroundColor: parseHexColor(tenant.branding.primaryColor),
        foregroundColor: Colors.white,
        child: Text(tenant.branding.seal, style: const TextStyle(fontWeight: FontWeight.w700)),
      );
}

class _ConfirmPhoneCard extends StatelessWidget {
  const _ConfirmPhoneCard({required this.onTap});
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(bottom: 16),
        child: Card(
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12), side: const BorderSide(color: Palette.beaconGold, width: 1.5)),
          child: ListTile(
            leading: const Icon(Icons.sms_outlined),
            title: const Text('Confirm your phone number'),
            subtitle: const Text('Payment receipts and allocation alerts go to this number.'),
            trailing: FilledButton(style: FilledButton.styleFrom(minimumSize: const Size(0, 40)), onPressed: onTap, child: const Text('Confirm')),
          ),
        ),
      );
}
