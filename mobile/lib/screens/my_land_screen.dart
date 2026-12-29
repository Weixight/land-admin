import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../api/plot_state.dart';
import '../api/sales_models.dart';
import '../format.dart';
import '../state/session.dart';
import '../theme.dart';
import '../widgets/estate_map.dart';
import '../widgets/ui.dart';

/// A subscriber's own land: where it is, what is paid and what comes next.
class MyLandScreen extends StatefulWidget {
  const MyLandScreen({super.key});

  @override
  State<MyLandScreen> createState() => _MyLandScreenState();
}

class _MyLandScreenState extends State<MyLandScreen> {
  List<({String estate, MyAllocation land})>? _mine;
  int _open = 0;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final found = await context.read<ApiClient>().myLand();
      if (!mounted) return;
      setState(() {
        _mine = [for (final e in found) for (final l in e.land) (estate: e.estate, land: l)];
        _open = 0;
        _error = null;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  @override
  Widget build(BuildContext context) {
    final session = context.watch<Session>();
    final user = session.auth?.user;
    final mine = _mine;
    final staff = session.workspace != null;
    final leave = staff ? null : OutlinedButton(key: const Key('sign-out'), onPressed: context.read<ApiClient>().logout, child: const Text('Sign out'));
    if (user == null) return const Scaffold();
    if (mine == null || mine.isEmpty) {
      return Scaffold(
        body: PageBody(back: staff ? 'Back' : null, onRefresh: _load, children: [
          const Text('My land', style: Type.h1),
          Problem(_error),
          if (!user.phoneConfirmed) ...[
            const Text('Your estate has your phone number on its records. Confirm yours to see the land it holds for you.'),
            FilledButton(onPressed: () => context.push('/verify-phone'), child: const Text('Confirm my number')),
          ] else if (mine == null && _error == null)
            const LinearProgressIndicator()
          else if (mine != null)
            Text('No estate holds land for the number ${user.phoneNumber}. If you bought land, ask the estate to check the number on your record. '
                'If you work for an estate, ask its administrator to add ${user.email} to the team.'),
          if (_error != null) FilledButton(onPressed: _load, child: const Text('Try again')),
          ?leave,
        ]),
      );
    }

    final (:estate, :land) = mine[_open];
    final a = land.allocation;
    final ids = {for (final p in a.parcels) p.landId};
    return Scaffold(
      body: SafeArea(
        bottom: false,
        child: Column(children: [
          SizedBox(
            height: (MediaQuery.sizeOf(context).height * 0.34).clamp(180, 340),
            child: EstateMapView(
              boundary: land.map.boundary,
              plots: [for (final p in land.map.parcels) MapPlot(id: p.id, label: p.label, corners: p.corners, state: ids.contains(p.id) ? a.state : PlotState.available)],
              selected: ids,
              near: true,
              label: 'Map showing ${parcelNames(a.parcels)}',
            ),
          ),
          Expanded(
            child: PageBody(back: staff ? 'Back' : null, onRefresh: _load, children: [
              if (mine.length > 1)
                Pick('Your land',
                    value: _open,
                    options: {for (final (i, m) in mine.indexed) i: '${parcelNames(m.land.allocation.parcels)}, ${m.land.allocation.parcels.first.estateName}'},
                    onChanged: (i) => setState(() => _open = i ?? 0)),
              Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(parcelNames(a.parcels), style: Type.h1),
                const SizedBox(height: 4),
                Text('${a.parcels.first.estateName}, ${sizeOf(a.squareMetres)}. ${a.status == 'Allotted' ? 'Allotted to you' : 'Reserved for you'} by $estate.'),
              ]),
              Container(
                padding: const EdgeInsets.all(18),
                decoration: BoxDecoration(color: Palette.plumDeep, borderRadius: BorderRadius.circular(16)),
                child: DefaultTextStyle.merge(
                  style: const TextStyle(color: Colors.white),
                  child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 10, children: [
                    if (a.balance <= 0)
                      const Text('Fully paid', style: Type.big)
                    else
                      Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                        Text(a.overdue > 0 ? 'Overdue now' : 'Next payment, by ${day(a.nextDueOn ?? a.agreedOn)}'),
                        Text(naira(a.overdue > 0 ? a.overdue : a.nextDueAmount ?? a.balance), style: Type.big.copyWith(fontSize: 32)),
                      ]),
                    PaidBar(a.share, paid: naira(a.paid), left: naira(a.balance < 0 ? 0 : a.balance), onPlum: true),
                  ]),
                ),
              ),
              const Text('Pay the company directly, then give the office your payment reference. It shows here once they record it.', style: Type.small),
              Facts(title: 'Payments recorded', note: land.payments.isEmpty ? 'None yet.' : null, [
                for (final p in land.payments) ('${day(p.paidOn)}\n${methodName(p.method)}${p.reference == null ? '' : ', ${p.reference}'}', naira(p.amount)),
              ]),
              ?leave,
            ]),
          ),
        ]),
      ),
    );
  }
}
