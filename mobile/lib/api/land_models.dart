/// Land and survey shapes returned by the API. They mirror LandAdmin.Contracts/Land.cs on the server.
library;

import '../survey/area_units.dart';
import '../survey/geodesy.dart';
import '../survey/survey_draft.dart';

double? _double(Object? v) => (v as num?)?.toDouble();

/// A size of plot that a ministry or estate allots.
class PlotSize {
  PlotSize.fromJson(Map<String, dynamic> j)
      : id = j['id'] as String,
        name = j['name'] as String,
        squareMetres = _double(j['squareMetres'])!;

  final String id;
  final String name;
  final double squareMetres;
}

/// An entire parcel, or one allotment inside it.
class Land {
  Land.fromJson(Map<String, dynamic> j)
      : id = j['id'] as String,
        parentId = j['parentId'] as String?,
        reference = j['reference'] as String,
        name = j['name'] as String,
        plotSizeName = j['plotSizeName'] as String,
        plotSize = _double(j['plotSquareMetres'])!,
        allottedQuantity = _double((j['allottedSize'] as Map<String, dynamic>?)?['quantity']),
        allottedUnit = j['allottedSize'] == null ? null : AreaUnit.parse((j['allottedSize'] as Map<String, dynamic>)['unit'] as String),
        allotted = _double(j['allottedSquareMetres']),
        surveyed = _double(j['surveyedSquareMetres']),
        signedSurveyId = j['signedSurveyId'] as String?,
        allotmentCount = j['allotmentCount'] as int;

  final String id;
  final String? parentId;
  final String reference;
  final String name;

  /// Square metres in one plot on this land.
  final double plotSize;
  final String plotSizeName;
  final double? allottedQuantity;
  final AreaUnit? allottedUnit;

  /// Square metres promised, and square metres in the signed survey.
  final double? allotted;
  final double? surveyed;
  final String? signedSurveyId;
  final int allotmentCount;

  /// For example "2 plots of 60 × 120 ft" or "1.5 acres".
  String get allottedText => '${allottedUnit!.formatQuantity(allottedQuantity!)}${allottedUnit == AreaUnit.plot ? ' of $plotSizeName' : ''}';

  bool get isAllotment => parentId != null;
  String get title => name.isEmpty ? reference : '$reference · $name';
}

class SurveySummary {
  SurveySummary.fromJson(Map<String, dynamic> j)
      : id = j['id'] as String,
        method = SurveyMethod.parse(j['method'] as String),
        isTitleGrade = j['grade'] == 'TitleGrade',
        status = j['status'] as String,
        squareMetres = _double(j['squareMetres'])!,
        uncertainty = _double(j['areaUncertainty'])!,
        submittedAt = DateTime.parse(j['submittedAt'] as String),
        capturedBy = j['capturedByName'] as String?;

  final String id;
  final SurveyMethod method;
  final bool isTitleGrade;
  final String status;
  final double squareMetres;
  final double uncertainty;
  final DateTime submittedAt;
  final String? capturedBy;
}

class LandDetail {
  LandDetail.fromJson(Map<String, dynamic> j)
      : land = Land.fromJson(j['land'] as Map<String, dynamic>),
        allotments = [for (final a in j['allotments'] as List) Land.fromJson(a as Map<String, dynamic>)],
        surveys = [for (final s in j['surveys'] as List) SurveySummary.fromJson(s as Map<String, dynamic>)],
        allotted = _double(j['allottedSquareMetres'])!,
        remaining = _double(j['remainingSquareMetres']);

  final Land land;
  final List<Land> allotments;
  final List<SurveySummary> surveys;
  final double allotted;
  final double? remaining;
}

class SurveyBeacon {
  SurveyBeacon.fromJson(Map<String, dynamic> j)
      : point = SurveyPoint.fromJson(j['point'] as Map<String, dynamic>),
        easting = _double(j['easting'])!,
        northing = _double(j['northing'])!;

  final SurveyPoint point;
  final double easting;
  final double northing;
}

/// One side of a boundary, as shown in a table.
typedef SideRow = ({String from, String to, double metres, double bearing});

/// A stored survey, with the figures the server worked out.
class Survey {
  Survey.fromJson(Map<String, dynamic> j)
      : id = j['id'] as String,
        landId = j['landId'] as String,
        landReference = j['landReference'] as String,
        method = SurveyMethod.parse(j['method'] as String),
        isTitleGrade = j['grade'] == 'TitleGrade',
        status = j['status'] as String,
        receiver = j['receiver'] as String?,
        correctionSource = j['correctionSource'] as String?,
        antennaHeight = _double(j['antennaHeight']),
        squareMetres = _double(j['squareMetres'])!,
        uncertainty = _double(j['areaUncertainty'])!,
        perimeter = _double(j['perimeterMetres'])!,
        misclosure = _double(j['misclosure']),
        utmZone = j['utmZone'] as String,
        beacons = [for (final p in j['points'] as List) SurveyBeacon.fromJson(p as Map<String, dynamic>)],
        sides = [
          for (final s in (j['sides'] as List).cast<Map<String, dynamic>>())
            (from: s['from'] as String, to: s['to'] as String, metres: _double(s['metres'])!, bearing: _double(s['gridBearing'])!),
        ],
        shortfalls = (j['shortfalls'] as List).cast<String>(),
        conflicts = (j['conflicts'] as List).cast<String>(),
        submittedAt = DateTime.parse(j['submittedAt'] as String),
        capturedBy = j['capturedByName'] as String?,
        surveyorName = j['surveyorName'] as String?,
        surveyorLicence = j['surveyorLicence'] as String?,
        decidedAt = j['decidedAt'] == null ? null : DateTime.parse(j['decidedAt'] as String),
        remarks = j['remarks'] as String?;

  final String id, landId, landReference;
  final SurveyMethod method;
  final bool isTitleGrade;
  final String status;
  final String? receiver, correctionSource;
  final double? antennaHeight;
  final double squareMetres, uncertainty, perimeter;
  final double? misclosure;
  final String utmZone;
  final List<SurveyBeacon> beacons;
  final List<SideRow> sides;
  final List<String> shortfalls, conflicts;
  final DateTime submittedAt;
  final String? capturedBy, surveyorName, surveyorLicence;
  final DateTime? decidedAt;
  final String? remarks;

  bool get isWaiting => status == 'Submitted';
  List<GeoPoint> get corners => [for (final b in beacons) b.point.position];
}
