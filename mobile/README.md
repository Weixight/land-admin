# Land Admin mobile app

Flutter app for Android and iOS. See the repository's README for how to run it.

- `lib/survey/` is the measuring engine: receiver data (`nmea.dart`), corrections (`ntrip_client.dart`), receiver connections (`links/`), averaging on a beacon (`point_averager.dart`) and area, sides and bearings (`geodesy.dart`).
- `lib/screens/land/` holds the land and survey screens.
