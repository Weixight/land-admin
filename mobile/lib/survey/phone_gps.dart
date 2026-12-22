import 'package:flutter/foundation.dart';
import 'package:geolocator/geolocator.dart';

import 'gnss_fix.dart';
import 'links/receiver_link.dart';

/// The phone's own GPS: good to a few metres, for inspections and rough sizes.
class PhoneGps {
  const PhoneGps();

  Stream<GnssFix> fixes() async* {
    if (!await Geolocator.isLocationServiceEnabled()) throw const LinkException('Turn on location on this phone and try again.');
    var permission = await Geolocator.checkPermission();
    if (permission == LocationPermission.denied) permission = await Geolocator.requestPermission();
    if (permission == LocationPermission.denied || permission == LocationPermission.deniedForever) {
      throw const LinkException('Allow location for this app in the phone\'s settings.');
    }
    if (await Geolocator.getLocationAccuracy() == LocationAccuracyStatus.reduced) {
      throw const LinkException('Allow precise location for this app in the phone\'s settings.');
    }

    final settings = defaultTargetPlatform == TargetPlatform.android
        // The phone's raw GPS, not Google's blend of Wi-Fi and masts.
        ? AndroidSettings(accuracy: LocationAccuracy.best, intervalDuration: const Duration(seconds: 1), forceLocationManager: true)
        : AppleSettings(accuracy: LocationAccuracy.best, activityType: ActivityType.otherNavigation);
    yield* Geolocator.getPositionStream(locationSettings: settings).map((p) => GnssFix(
          latitude: p.latitude,
          longitude: p.longitude,
          ellipsoidHeight: p.altitude == 0 ? null : p.altitude,
          quality: FixQuality.autonomous,
          horizontalAccuracy: p.accuracy > 0 ? p.accuracy : null,
          isMocked: p.isMocked,
          receivedAt: p.timestamp.toUtc(),
        ));
  }
}
