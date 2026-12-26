/// Estate maps, corners and paper plans as the API returns them. They mirror LandAdmin.Contracts/Maps.cs and Plans.cs.
library;

import '../survey/geodesy.dart';

double? _double(Object? v) => (v as num?)?.toDouble();
List<PlanePoint> _points(Object? v) => [for (final p in v as List) PlanePoint(_double((p as Map)['east'])!, _double(p['north'])!)];

typedef MapParcel = ({String id, String label, List<PlanePoint> corners});

/// The shapes to draw, in metres on the plan's own grid.
class EstateMap {
  EstateMap.fromJson(Map<String, dynamic> j)
      : boundary = _points(j['boundary']),
        parcels = [for (final p in (j['parcels'] as List).cast<Map<String, dynamic>>()) (id: p['landId'] as String, label: p['label'] as String, corners: _points(p['corners']))],
        unplaced = j['unplaced'] as int;

  /// Empty until the land has a survey or an adopted paper plan.
  final List<PlanePoint> boundary;
  final List<MapParcel> parcels;

  /// How many pieces have no position, so they are not drawn.
  final int unplaced;
}

class CutPreview {
  CutPreview.fromJson(Map<String, dynamic> j)
      : corners = _points(j['corners']),
        squareMetres = _double(j['squareMetres'])!,
        open = _double(j['openSquareMetres'])!;
  final List<PlanePoint> corners;
  final double squareMetres, open;
}

/// Where a land's corners are, to find them on the ground.
class LandCorners {
  LandCorners.fromJson(Map<String, dynamic> j)
      : source = j['source'] as String?,
        corners = [
          for (final c in (j['corners'] as List).cast<Map<String, dynamic>>())
            (label: c['label'] as String, at: c['latitude'] == null ? null : GeoPoint(_double(c['latitude'])!, _double(c['longitude'])!)),
        ];

  /// Survey, PaperPlan or Layout.
  final String? source;
  final List<({String label, GeoPoint? at})> corners;

  /// Empty when the land is on a grid that can't be turned into GPS positions.
  List<GeoPoint> get positions => corners.any((c) => c.at == null) ? const [] : [for (final c in corners) c.at!];
}

/// One line of the list of surveys and paper plans.
class SurveyRecord {
  SurveyRecord.fromJson(Map<String, dynamic> j)
      : id = j['id'] as String,
        isPlan = j['kind'] == 'Plan',
        landName = (j['landName'] as String).isEmpty ? j['landReference'] as String : j['landName'] as String,
        method = j['method'] as String?,
        squareMetres = _double(j['squareMetres']),
        addedAt = DateTime.parse(j['addedAt'] as String),
        status = j['status'] as String;

  final String id;
  final bool isPlan;
  final String landName;
  final String? method;
  final double? squareMetres;
  final DateTime addedAt;
  final String status;

  bool get isOpen => isPlan ? status != 'Adopted' : status == 'Submitted';
}

/// A paper plan and the boundary worked out from it.
class PaperPlan {
  PaperPlan.fromJson(Map<String, dynamic> j)
      : id = j['id'] as String,
        landId = j['landId'] as String,
        landReference = j['landReference'] as String,
        status = j['status'] as String,
        contentType = (j['file'] as Map)['contentType'] as String,
        planNumber = j['planNumber'] as String?,
        surveyorName = j['surveyorName'] as String?,
        surveyedOn = j['surveyedOn'] as String?,
        stated = _double(j['statedSquareMetres']),
        entry = j['entry'] as Map<String, dynamic>?,
        squareMetres = _double(j['squareMetres']),
        blocker = j['blocker'] as String?,
        warnings = (j['warnings'] as List).cast<String>(),
        conflicts = (j['conflicts'] as List).cast<String>();

  final String id, landId, landReference;

  /// Imported, Digitized or Adopted.
  final String status;
  final String contentType;
  final String? planNumber, surveyorName, surveyedOn;
  final double? stated;
  final Map<String, dynamic>? entry;
  final double? squareMetres;
  final String? blocker;
  final List<String> warnings, conflicts;
}
