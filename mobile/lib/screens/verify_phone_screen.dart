import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../state/session.dart';
import '../widgets/form_page.dart';

class VerifyPhoneScreen extends StatefulWidget {
  const VerifyPhoneScreen({super.key});

  @override
  State<VerifyPhoneScreen> createState() => _VerifyPhoneScreenState();
}

class _VerifyPhoneScreenState extends State<VerifyPhoneScreen> {
  final _code = TextEditingController();
  bool _busy = false;
  String? _error;
  String? _notice;

  Future<void> _run(Future<void> Function() action) async {
    setState(() {
      _busy = true;
      _error = null;
      _notice = null;
    });
    try {
      await action();
    } on ApiException catch (e) {
      setState(() => _error = e.message);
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
  Widget build(BuildContext context) {
    final api = context.read<ApiClient>();
    final phone = context.watch<Session>().auth?.user.phoneNumber ?? 'your phone';
    return Scaffold(
      appBar: AppBar(title: const Text('Confirm your phone')),
      body: FormPage(children: [
        Text('We sent a 6-digit code by SMS to $phone. Payment receipts and allocation alerts go to this number.'),
        const SizedBox(height: 20),
        TextField(
          controller: _code,
          keyboardType: TextInputType.number,
          maxLength: 6,
          textAlign: TextAlign.center,
          style: const TextStyle(fontSize: 24, letterSpacing: 8),
          decoration: const InputDecoration(labelText: '6-digit code', counterText: ''),
        ),
        const SizedBox(height: 16),
        ErrorText(_error),
        if (_notice != null) Padding(padding: const EdgeInsets.only(bottom: 12), child: Text(_notice!)),
        FilledButton(
          onPressed: _busy
              ? null
              : () => _run(() async {
                    await api.verifyPhone(_code.text.trim());
                    if (context.mounted) context.go('/');
                  }),
          child: const Text('Confirm'),
        ),
        const SizedBox(height: 12),
        OutlinedButton(
          onPressed: _busy
              ? null
              : () => _run(() async {
                    await api.sendPhoneCode();
                    setState(() => _notice = 'A new code is on its way.');
                  }),
          child: const Text('Send a new code'),
        ),
        TextButton(onPressed: () => context.go('/'), child: const Text('Do this later')),
      ]),
    );
  }
}
