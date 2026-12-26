import 'package:material_ui/material_ui.dart';

import '../api/api_client.dart';
import '../theme.dart';
import 'ui.dart';

/// A form in a bottom sheet. It stays open with the reason if saving fails, and returns true once saved.
Future<bool> showFormSheet(BuildContext context, {required String title, required String action, required Widget Function(StateSetter) fields, required Future<void> Function() save}) async =>
    await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      builder: (_) => _FormSheet(title: title, action: action, fields: fields, save: save),
    ) ??
    false;

class _FormSheet extends StatefulWidget {
  const _FormSheet({required this.title, required this.action, required this.fields, required this.save});
  final String title, action;
  final Widget Function(StateSetter) fields;
  final Future<void> Function() save;

  @override
  State<_FormSheet> createState() => _FormSheetState();
}

class _FormSheetState extends State<_FormSheet> {
  String? _error;
  bool _busy = false;

  Future<void> _save() async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await widget.save();
      if (mounted) Navigator.pop(context, true);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => SingleChildScrollView(
        padding: EdgeInsets.fromLTRB(20, 24, 20, 20 + MediaQuery.viewInsetsOf(context).bottom),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 16, children: [
          Text(widget.title, style: Type.h2),
          widget.fields(setState),
          Problem(_error),
          FilledButton(key: const Key('save'), onPressed: _busy ? null : _save, child: Text(widget.action)),
        ]),
      );
}
