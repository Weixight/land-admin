import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../state/session.dart';
import '../theme.dart';
import '../widgets/ui.dart';

class RegisterScreen extends StatefulWidget {
  const RegisterScreen({super.key});

  @override
  State<RegisterScreen> createState() => _RegisterScreenState();
}

class _RegisterScreenState extends State<RegisterScreen> {
  final _name = TextEditingController(), _email = TextEditingController(), _phone = TextEditingController(), _password = TextEditingController();
  bool _busy = false;
  String? _error;

  Future<void> _register() async {
    setState(() {
      _busy = true;
      _error = null;
    });
    final router = GoRouter.of(context);
    try {
      await context.read<ApiClient>().register(fullName: _name.text.trim(), email: _email.text.trim(), phoneNumber: _phone.text.trim(), password: _password.text);
      router.go('/verify-phone');
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  void dispose() {
    for (final c in [_name, _email, _phone, _password]) {
      c.dispose();
    }
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        body: PageBody(back: 'Back to sign in', children: [
          const Text('Create your account', style: Type.h1),
          Field('Full name', _name, fill: const [AutofillHints.name]),
          Field('Email', _email, keyboard: TextInputType.emailAddress, fill: const [AutofillHints.email]),
          Field('Phone number', _phone, hint: 'the one your estate has for you', keyboard: TextInputType.phone, fill: const [AutofillHints.telephoneNumber]),
          Field('Password', _password, hint: '8 characters or more, with a capital letter, a small letter and a number', secret: true),
          Problem(_error),
          FilledButton(onPressed: _busy ? null : _register, child: Text(_busy ? 'Creating your account' : 'Create account')),
        ]),
      );
}

class VerifyPhoneScreen extends StatefulWidget {
  const VerifyPhoneScreen({super.key});

  @override
  State<VerifyPhoneScreen> createState() => _VerifyPhoneScreenState();
}

class _VerifyPhoneScreenState extends State<VerifyPhoneScreen> {
  final _code = TextEditingController();
  bool _busy = false;
  String? _error;

  Future<void> _run(Future<void> Function(ApiClient api) action) async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await action(context.read<ApiClient>());
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  void dispose() {
    _code.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        body: PageBody(children: [
          const Text('Confirm your phone', style: Type.h1),
          Text('We sent a 6-digit code by SMS to ${context.watch<Session>().auth?.user.phoneNumber ?? 'your phone'}. It works for 10 minutes.'),
          Field('6-digit code', _code, keyboard: TextInputType.number, fill: const [AutofillHints.oneTimeCode]),
          Problem(_error),
          FilledButton(
              onPressed: _busy
                  ? null
                  : () => _run((api) async {
                        await api.verifyPhone(_code.text.trim());
                        if (context.mounted) context.go('/');
                      }),
              child: const Text('Confirm')),
          OutlinedButton(
              onPressed: _busy
                  ? null
                  : () => _run((api) async {
                        await api.sendPhoneCode();
                        if (context.mounted) say(context, 'A new code is on its way.');
                      }),
              child: const Text('Send a new code')),
          TextButton(onPressed: () => context.go('/'), child: const Text('Do this later')),
        ]),
      );
}
