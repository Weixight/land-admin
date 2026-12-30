import 'api/land_models.dart';
import 'api/sales_models.dart';
import 'survey/area_units.dart';

/// Money, dates and sizes the way the estate's staff say them. The web app uses the same words.
String naira(double n) {
  final whole = n == n.roundToDouble();
  final text = formatNumber(n.abs(), whole ? 0 : 2);
  // Kobo always has two digits.
  final kobo = whole || !text.contains('.') ? text : text.padRight(text.indexOf('.') + 3, '0');
  return '${n < 0 ? '−' : ''}₦$kobo';
}

/// A total people take in at a glance, such as ₦412.5 million.
String shortNaira(double n) => n >= 1e9
    ? '₦${formatNumber(n / 1e9, 2)} billion'
    : n >= 1e6
        ? '₦${formatNumber(n / 1e6, 1)} million'
        : naira(n);

const _months = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
String day(DateTime d) => '${d.day} ${_months[d.month - 1]} ${d.year}';

/// The day in the form the API takes.
String isoDay(DateTime d) => '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

/// Square metres for a plot, acres and hectares for a farm.
String sizeOf(double m2) => m2 >= AreaUnit.squareMetresPerAcre
    ? '${formatNumber(m2 / AreaUnit.squareMetresPerAcre, 1)} acres (${formatNumber(m2 / 10000, 1)} ha)'
    : '${formatNumber(m2, 0)} m²';

/// Reads an amount typed with or without the naira sign and commas.
double? readMoney(String text) {
  final v = double.tryParse(text.replaceAll(RegExp(r'[₦,\s]'), ''));
  return v == null || !v.isFinite || v < 0 ? null : v;
}

/// Such as "Plots A1 and A2".
String parcelNames(List<HeldParcel> parcels) => landNames([for (final p in parcels) (p.label, p.use == 'Farmland')]);

String landNames(List<(String label, bool farm)> parcels) {
  final names = [for (final p in parcels) p.$1];
  final word = parcels.every((p) => p.$2) ? 'Parcel' : 'Plot';
  if (names.length == 1) return '$word ${names.first}';
  if (names.length > 6) return '${word}s ${names.take(5).join(', ')} and ${names.length - 5} more';
  return '${word}s ${names.take(names.length - 1).join(', ')} and ${names.last}';
}

String nextPayment(Allocation a) => a.balance <= 0
    ? 'None, fully paid'
    : a.overdue > 0
        ? '${naira(a.overdue)} overdue'
        : '${naira(a.nextDueAmount ?? a.balance)} by ${day(a.nextDueOn ?? a.agreedOn)}';

String paymentPlan(Allocation a) => a.months == 0 ? 'All at once' : '${naira(a.firstPayment)} first, then ${a.months} monthly payments of ${naira(a.monthlyPayment)}';

const paymentMethods = {'BankTransfer': 'Bank transfer', 'BankDeposit': 'Bank deposit', 'Cheque': 'Cheque', 'Pos': 'POS', 'Cash': 'Cash', 'Other': 'Other'};
String methodName(String m) => paymentMethods[m] ?? m;

String landTitle(Land l) => l.isAllotment ? landNames([(l.label, l.isFarm)]) : (l.name.isEmpty ? l.reference : l.name);

/// A percentage, such as 7.5%.
String percent(double rate) => '${plainRate(rate)}%';
String plainRate(double rate) => rate == rate.roundToDouble() ? '${rate.round()}' : '$rate';

/// Such as "3 plots".
String count(int n, String one, [String? many]) => '$n ${n == 1 ? one : many ?? '${one}s'}';

/// Up to two letters for someone's name.
String initials(String name) {
  final words = name.split(RegExp(r'[^\p{L}\p{N}]+', unicode: true)).where((w) => w.isNotEmpty).toList();
  if (words.isEmpty) return '?';
  return (words.first.substring(0, 1) + (words.length > 1 ? words.last.substring(0, 1) : '')).toUpperCase();
}

const _fullMonths = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
String monthName(DateTime d) => _fullMonths[d.month - 1];

String greeting(DateTime now) => now.hour < 12 ? 'Good morning' : now.hour < 16 ? 'Good afternoon' : 'Good evening';
