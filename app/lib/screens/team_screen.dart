import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../api/models.dart';
import '../state/session.dart';

/// For a tenant administrator: staff and the roles they hold in this ministry or estate.
class TeamScreen extends StatefulWidget {
  const TeamScreen({super.key});

  @override
  State<TeamScreen> createState() => _TeamScreenState();
}

class _TeamScreenState extends State<TeamScreen> {
  final _email = TextEditingController();
  String _role = Roles.surveyOfficer;
  List<Member>? _members;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _email.dispose();
    super.dispose();
  }

  void _say(String message) => ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(message)));

  Future<void> _load() async {
    try {
      final members = await context.read<ApiClient>().members();
      if (mounted) setState(() => _members = members);
    } on ApiException catch (e) {
      if (mounted) {
        setState(() => _members = const []);
        _say(e.message);
      }
    }
  }

  Future<void> _grant() async {
    final email = _email.text.trim();
    setState(() => _busy = true);
    try {
      await context.read<ApiClient>().grantRole(email, _role);
      _email.clear();
      _say('${Roles.label(_role)} granted to $email.');
      await _load();
    } on ApiException catch (e) {
      _say(e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _revoke(Member m, String role) async {
    try {
      await context.read<ApiClient>().revokeRole(m.userId, role);
      _say('${Roles.label(role)} removed from ${m.fullName}.');
      await _load();
    } on ApiException catch (e) {
      _say(e.message);
    }
  }

  @override
  Widget build(BuildContext context) {
    final tenant = context.watch<Session>().workspace?.tenant;
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: const Text('Team and roles')),
      body: Center(
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: 820),
          child: ListView(
            padding: const EdgeInsets.all(20),
            children: [
              Text('Staff of ${tenant?.name ?? ''} and the roles they hold here. Every change is written to the audit trail.'),
              const SizedBox(height: 16),
              Card(
                child: Padding(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Text('Give someone a role', style: theme.textTheme.titleMedium),
                      const SizedBox(height: 12),
                      TextField(controller: _email, keyboardType: TextInputType.emailAddress, decoration: const InputDecoration(labelText: 'Their account email')),
                      const SizedBox(height: 12),
                      DropdownButtonFormField<String>(
                        initialValue: _role,
                        decoration: const InputDecoration(labelText: 'Role'),
                        items: [for (final r in Roles.staff) DropdownMenuItem(value: r, child: Text(Roles.label(r)))],
                        onChanged: (r) => setState(() => _role = r ?? _role),
                      ),
                      const SizedBox(height: 12),
                      FilledButton(onPressed: _busy ? null : _grant, child: const Text('Grant role')),
                    ],
                  ),
                ),
              ),
              const SizedBox(height: 16),
              if (_members == null) const LinearProgressIndicator(),
              for (final m in _members ?? const <Member>[])
                Padding(
                  padding: const EdgeInsets.only(bottom: 8),
                  child: Card(
                    child: ListTile(
                      title: Text(m.fullName),
                      subtitle: Text(m.email),
                      trailing: Wrap(
                        spacing: 6,
                        children: [for (final r in m.roles) InputChip(label: Text(Roles.label(r)), onDeleted: () => _revoke(m, r))],
                      ),
                    ),
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }
}
