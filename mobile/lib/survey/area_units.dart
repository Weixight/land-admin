/// The basis land is allotted and reported on. Names match the API.
enum AreaUnit {
  plot('Plot', 'plot', 'plots'),
  acre('Acre', 'acre', 'acres'),
  hectare('Hectare', 'hectare', 'hectares'),
  squareMetre('SquareMetre', 'm²', 'm²');

  const AreaUnit(this.apiName, this.one, this.many);

  final String apiName;
  final String one;
  final String many;

  static const squareMetresPerAcre = 4046.8564224;

  /// One plot of 60 ft by 120 ft, until the ministry or estate sets its own.
  static const defaultPlot = 60 * 120 * 0.09290304;

  static AreaUnit parse(String name) => values.firstWhere((u) => u.apiName == name);

  double squareMetres(double plotSize) => switch (this) {
        plot => plotSize,
        acre => squareMetresPerAcre,
        hectare => 10000,
        squareMetre => 1,
      };

  double fromSquareMetres(double area, double plotSize) => area / squareMetres(plotSize);

  /// For example "2.5 plots", "1 acre" or "4,046.9 m²".
  String format(double area, double plotSize) => formatQuantity(fromSquareMetres(area, plotSize));

  String formatQuantity(double quantity) {
    final text = formatNumber(quantity, this == squareMetre ? 1 : 3);
    return '$text ${text == '1' ? one : many}';
  }
}

/// Thousands separators, and no trailing zeros.
String formatNumber(double value, int decimals) {
  var text = value.abs().toStringAsFixed(decimals);
  if (text.contains('.')) text = text.replaceFirst(RegExp(r'\.?0+$'), '');
  final parts = text.split('.');
  final whole = parts[0].replaceAllMapped(RegExp(r'(\d)(?=(\d{3})+$)'), (m) => '${m[1]},');
  final sign = value < 0 && text != '0' ? '-' : '';
  return '$sign$whole${parts.length > 1 ? '.${parts[1]}' : ''}';
}
