import 'dart:async';

import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../../api/api_client.dart';
import '../../api/sales_models.dart';
import '../../format.dart';
import '../../theme.dart';
import '../../widgets/ui.dart';

/// Every piece of land reserved or allotted, and how much of it is paid.
class AllocationsScreen extends StatefulWidget {
  const AllocationsScreen({super.key, this.status});
  final String? status;

  @override
  State<AllocationsScreen> createState() => _AllocationsScreenState();
}

class _AllocationsScreenState extends State<AllocationsScreen> {
  static const _page = 50;
  static const _states = {null: 'All', 'Reserved': 'Reserved', 'Ready': 'Paid, ready to allot', 'Allotted': 'Allotted', 'Cancelled': 'Cancelled'};

  final _search = TextEditingController();
  late String? _status = _states.containsKey(widget.status) ? widget.status : null;
  List<Allocation>? _found;
  int _take = _page;
  String? _error;
  Timer? _wait;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _wait?.cancel();
    _search.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    final search = _search.text.trim(), status = _status;
    try {
      final found = await context.read<ApiClient>().allocations(search: search, status: status, take: _take);
      if (!mounted || search != _search.text.trim() || status != _status) return;
      setState(() {
        _found = found;
        _error = null;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  @override
  Widget build(BuildContext context) {
    final found = _found;
    return Scaffold(
      body: PageBody(back: 'Everything else', onBack: () => context.go('/more'), onRefresh: _load, children: [
        const Text('Allocations', style: Type.h1),
        Pick<String?>('Show', value: _status, options: _states, onChanged: (s) {
          setState(() {
            _status = s;
            _found = null;
            _take = _page;
          });
          _load();
        }),
        Field('Search by name or plot', _search, key: const Key('search'), keyboard: TextInputType.visiblePassword, onChanged: (_) {
          _wait?.cancel();
          _take = _page;
          _wait = Timer(const Duration(milliseconds: 350), _load);
        }),
        Problem(_error),
        if (found == null && _error == null) const LinearProgressIndicator(),
        if (found != null)
          Panel([
            const Text('Tap one to see it on the map.', style: Type.small),
            for (final a in found)
              OpenRow(
                leading: Avatar(a.subscriberName),
                title: a.subscriberName,
                about: '${parcelNames(a.parcels)}, ${a.parcels.first.estateName}, ${a.status.toLowerCase()}',
                trailing: Text('${(a.share * 100).floor()}%', style: Type.bold),
                onTap: () => context.go('/land?estate=${a.parcels.first.estateId}&plot=${a.parcels.first.landId}'),
              ),
            if (found.isEmpty) Padding(padding: const EdgeInsets.symmetric(vertical: 10), child: Text(_search.text.trim().isEmpty && _status == null ? 'Nothing has been allotted yet.' : 'No allocation matches.', style: Type.mute)),
            if (found.length >= _take)
              TextButton(
                  onPressed: () {
                    _take += _page;
                    _load();
                  },
                  child: const Text('Show more')),
          ]),
      ]),
    );
  }
}
