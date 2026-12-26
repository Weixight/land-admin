# Land Admin mobile app

Flutter app for Android and iOS. See the repository's README for how to run it.

- `lib/survey/` is the measuring engine: receiver data (`nmea.dart`), corrections (`ntrip_client.dart`), receiver connections (`links/`), averaging on a beacon (`point_averager.dart`) and area, sides and bearings (`geodesy.dart`).
- `lib/screens/` holds the screens: `land_screen.dart` is the estate map, `survey/` the measuring, corner finding and paper plans, and `sales/` payments and subscribers.
- `lib/widgets/estate_map.dart` draws the maps, and `lib/theme.dart` holds the colours and type.
