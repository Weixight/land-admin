import 'package:material_ui/material_ui.dart';

import '../api/land_models.dart';
import '../survey/area_units.dart';
import '../survey/geodesy.dart';
import '../theme.dart';
import 'ui.dart';

/// One measured area in every unit people use: square metres, plots, acres and hectares.
class MeasuredSize extends StatelessWidget {
  const MeasuredSize({super.key, required this.title, required this.squareMetres, required this.plotSize, this.uncertainty});

  final String title;
  final double squareMetres, plotSize;
  final double? uncertainty;

  String _count(AreaUnit u) => formatNumber(u.fromSquareMetres(squareMetres, plotSize), 3);

  @override
  Widget build(BuildContext context) => Column(crossAxisAlignment: CrossAxisAlignment.start, spacing: 8, children: [
        if (title.isNotEmpty) Text(title, style: Type.mute),
        Text('${formatNumber(squareMetres, 1)} m²', style: Type.big),
        if (uncertainty != null) Text('Give or take ${formatNumber(uncertainty!, uncertainty! < 10 ? 1 : 0)} m²', style: Type.mute),
        Row(children: [
          for (final u in [AreaUnit.plot, AreaUnit.acre, AreaUnit.hectare])
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(_count(u), style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w700)),
                Text(_count(u) == '1' ? u.one : u.many),
              ]),
            ),
        ]),
        Text('One plot here is ${formatNumber(plotSize, 1)} m².', style: Type.small),
      ]);
}

class SidesTable extends StatelessWidget {
  const SidesTable(this.sides, {super.key});
  final List<SideRow> sides;

  static List<SideRow> rowsOf(BoundaryFigure f, List<String> labels) =>
      [for (final s in f.sides()) (from: labels[s.from], to: labels[s.to], metres: s.metres, bearing: s.gridBearing)];

  @override
  Widget build(BuildContext context) => Facts(title: 'Sides', note: 'Bearings are from UTM grid north.', [
        for (final s in sides) ('${s.from} to ${s.to}', '${s.metres.toStringAsFixed(2)} m (${(s.metres / 0.3048).toStringAsFixed(1)} ft)\n${formatBearing(s.bearing)}'),
      ]);
}
