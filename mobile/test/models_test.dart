import 'package:flutter_test/flutter_test.dart';
import 'package:land_admin/api/models.dart';

import 'fakes.dart';

void main() {
  test('auth response survives a round trip through storage JSON', () {
    final auth = AuthResponse.fromJson(authJson());
    final again = AuthResponse.fromJson(auth.toJson());
    expect(again.user.fullName, 'Adebayo Ogunleye');
    expect(again.user.firstName, 'Adebayo');
    expect(again.refreshToken, 'refresh-1');
  });

  test('an estate tenant knows it is an estate and names its state', () {
    final t = Tenant.fromJson(greenfield);
    expect(t.isEstate, isTrue);
    expect(t.kindLabel, 'Private estate');
    expect(t.parentStateSlug, 'oyo');
  });

  test('role labels read as plain words', () {
    expect(Roles.label(Roles.surveyOfficer), 'Survey officer');
    expect(Roles.label(Roles.approver), 'Approver');
  });
}
