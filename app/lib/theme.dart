import 'package:material_ui/material_ui.dart';

/// The design's palette. A tenant changes only the primary colour.
abstract final class Palette {
  static const landGreen = Color(0xFF0B6B3A);
  static const ink = Color(0xFF14211A);
  static const beaconGold = Color(0xFFF2B84B);
  static const surface = Color(0xFFF6F8F5);
  static const muted = Color(0xFF5B6B62);
}

Color parseHexColor(String? hex, {Color fallback = Palette.landGreen}) {
  if (hex == null) return fallback;
  final h = hex.replaceFirst('#', '');
  final value = int.tryParse(h.length == 6 ? 'FF$h' : h, radix: 16);
  return value == null ? fallback : Color(value);
}

ThemeData buildTheme(Color primary) {
  final scheme = ColorScheme.fromSeed(
    seedColor: primary,
    primary: primary,
    secondary: Palette.beaconGold,
    surface: Colors.white,
    onSurface: Palette.ink,
  );
  return ThemeData(
    colorScheme: scheme,
    scaffoldBackgroundColor: Palette.surface,
    appBarTheme: AppBarTheme(backgroundColor: primary, foregroundColor: Colors.white),
    inputDecorationTheme: const InputDecorationTheme(filled: true, fillColor: Colors.white, border: OutlineInputBorder()),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48), backgroundColor: primary),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(minimumSize: const Size(48, 48), foregroundColor: primary),
    ),
    cardTheme: const CardThemeData(color: Colors.white, elevation: 0, margin: EdgeInsets.zero,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.all(Radius.circular(12)), side: BorderSide(color: Color(0xFFDDE3DF)))),
  );
}
