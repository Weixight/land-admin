import 'package:material_ui/material_ui.dart';

/// The estate design's colours. Red is only for boundaries and what is selected.
abstract final class Palette {
  static const plum = Color(0xFF4B2A59);
  static const plumDeep = Color(0xFF3A1F47);
  static const plumLit = Color(0xFF6E4A7E);
  static const plumSoft = Color(0xFFF1E8F5);
  static const ochre = Color(0xFFEDB64B);
  static const red = Color(0xFFD21F3C);
  static const error = Color(0xFFA02C16);
  static const good = Color(0xFF2F5716);
  static const ground = Color(0xFFCFE0B8);
  static const land = Color(0xFFB4CF92);
  static const kept = Color(0xFF98BB72);
  static const road = Color(0xFFE6CDB2);
  static const ink = Color(0xFF1B1420);
  static const mute = Color(0xFF655C6B);
  static const line = Color(0xFFE4DEE8);
  static const border = Color(0xFF9A8FA1);
  static const panel = Color(0xFFF7F4F9);

  /// Behind the white cards.
  static const page = Color(0xFFF4F1F6);
}

/// The soft colours behind icons, initials and short labels.
enum Hue {
  plum(Color(0xFFEFE4F4), Color(0xFF4B2A59)),
  gold(Color(0xFFFBEBC8), Color(0xFF6B4700)),
  teal(Color(0xFFD5EEEE), Color(0xFF0F5257)),
  land(Color(0xFFDCEFD0), Color(0xFF2F5716)),
  red(Color(0xFFFBDFD8), Color(0xFFA02C16)),
  slate(Color(0xFFE3E4EE), Color(0xFF3A3F5C));

  const Hue(this.fill, this.ink);
  final Color fill, ink;

  /// The same person always gets the same colour, here and on the web.
  static Hue of(String name) => values[name.codeUnits.fold(0, (a, b) => a + b) % values.length];
}

abstract final class Type {
  static const h1 = TextStyle(fontFamily: 'ArchivoHeading', fontSize: 30, fontWeight: FontWeight.w700, height: 1.1, color: Palette.ink);
  static const h2 = TextStyle(fontFamily: 'ArchivoHeading', fontSize: 24, fontWeight: FontWeight.w700, height: 1.15, color: Palette.ink);
  static const h3 = TextStyle(fontSize: 18, fontWeight: FontWeight.w700, height: 1.25, color: Palette.ink);
  static const big = TextStyle(fontFamily: 'ArchivoHeading', fontSize: 36, fontWeight: FontWeight.w700, height: 1.05, fontFeatures: [FontFeature.tabularFigures()]);
  static const bold = TextStyle(fontWeight: FontWeight.w700);
  static const mute = TextStyle(color: Palette.mute);
  static const small = TextStyle(color: Palette.mute, fontSize: 14);
}

ThemeData buildTheme() {
  const radius = BorderRadius.all(Radius.circular(10));
  const label = TextStyle(fontFamily: 'Archivo', fontSize: 16, fontWeight: FontWeight.w600);
  OutlineInputBorder border(Color c, double w) => OutlineInputBorder(borderRadius: radius, borderSide: BorderSide(color: c, width: w));
  return ThemeData(
    fontFamily: 'Archivo',
    colorScheme: ColorScheme.fromSeed(
      seedColor: Palette.plum,
      primary: Palette.plum,
      onPrimary: Colors.white,
      secondary: Palette.ochre,
      onSecondary: Palette.ink,
      error: Palette.error,
      surface: Colors.white,
      onSurface: Palette.ink,
      surfaceTint: Colors.transparent,
    ),
    scaffoldBackgroundColor: Palette.page,
    textTheme: const TextTheme(bodyMedium: TextStyle(fontSize: 16, height: 1.4), bodyLarge: TextStyle(fontSize: 16, height: 1.4)),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: Colors.white,
      constraints: const BoxConstraints(minHeight: 50),
      contentPadding: const EdgeInsets.symmetric(horizontal: 12, vertical: 13),
      border: border(Palette.border, 1),
      enabledBorder: border(Palette.border, 1),
      focusedBorder: border(Palette.plum, 2),
    ),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52), backgroundColor: Palette.plum, foregroundColor: Colors.white, textStyle: label, shape: const RoundedRectangleBorder(borderRadius: radius)),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(
          minimumSize: const Size(48, 48),
          padding: const EdgeInsets.symmetric(horizontal: 14),
          backgroundColor: Colors.white,
          foregroundColor: Palette.plum,
          side: const BorderSide(color: Color(0xFFB9AEC0)),
          textStyle: label,
          shape: const RoundedRectangleBorder(borderRadius: radius)),
    ),
    textButtonTheme: TextButtonThemeData(
      style: TextButton.styleFrom(
          minimumSize: const Size(44, 44), foregroundColor: Palette.plum, padding: const EdgeInsets.symmetric(horizontal: 4), textStyle: label.copyWith(decoration: TextDecoration.underline)),
    ),
    progressIndicatorTheme: const ProgressIndicatorThemeData(color: Palette.plum, linearTrackColor: Palette.line),
    snackBarTheme: const SnackBarThemeData(backgroundColor: Palette.ink, contentTextStyle: TextStyle(fontFamily: 'Archivo', fontSize: 16, color: Colors.white), behavior: SnackBarBehavior.floating),
    bottomSheetTheme: const BottomSheetThemeData(backgroundColor: Colors.white, shape: RoundedRectangleBorder(borderRadius: BorderRadius.vertical(top: Radius.circular(18)))),
    dialogTheme: const DialogThemeData(backgroundColor: Colors.white, shape: RoundedRectangleBorder(borderRadius: BorderRadius.all(Radius.circular(14)))),
  );
}
