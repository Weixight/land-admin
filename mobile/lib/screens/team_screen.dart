import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../api/models.dart';
import '../state/session.dart';
import '../theme.dart';
import '../widgets/ui.dart';

/// For a tenant administrator: staff and the roles they hold in this estate.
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

  void _say(String message) {
    if (mounted) say(context, message);
  }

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
    return Scaffold(
      body: PageBody(back: 'Back', onRefresh: _load, children: [
        const Text('Team and roles', style: Type.h1),
        Text('The people who work for ${tenant?.name ?? 'this estate'}. Every change is kept in the activity log.'),
        Container(
          padding: const EdgeInsets.all(16),
          decoration: BoxDecoration(color: Palette.panel, borderRadius: BorderRadius.circular(8)),
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 12, children: [
            const Text('Give someone a role', style: Type.h3),
            const Text('They need an account first.'),
            Field('Their account email', _email, keyboard: TextInputType.emailAddress),
            Pick('Role', value: _role, options: {for (final r in Roles.staff) r: Roles.label(r)}, onChanged: (r) => setState(() => _role = r ?? _role)),
            FilledButton(onPressed: _busy ? null : _grant, child: const Text('Give role')),
          ]),
        ),
        if (_members == null) const LinearProgressIndicator(),
        for (final m in _members ?? const <Member>[])
          Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Text(m.fullName, style: Type.bold),
            Text(m.email, style: Type.mute),
            for (final r in m.roles) Row(children: [Expanded(child: Text(Roles.label(r))), TextButton(onPressed: () => _revoke(m, r), child: const Text('Remove'))]),
            const Divider(color: Palette.line),
          ]),
      ]),
    );
  }
}
