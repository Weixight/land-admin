import 'package:flutter_test/flutter_test.dart';
import 'package:land_admin/api/land_models.dart';
import 'package:land_admin/api/models.dart';
import 'package:land_admin/api/plot_state.dart';
import 'package:land_admin/format.dart';

import 'fakes.dart';

void main() {
  test('auth response survives a round trip through storage JSON', () {
    final auth = AuthResponse.fromJson(authJson());
    final again = AuthResponse.fromJson(auth.toJson());
    expect(again.user.fullName, 'Adebayo Ogunleye');
    expect(again.user.firstName, 'Adebayo');
    expect(again.refreshToken, 'refresh-1');
  });

  test('only an estate\'s own staff work in its workspace', () {
    Workspace of(String kind, List<String> roles) => Workspace.fromJson({'tenant': {...greenfield, 'kind': kind}, 'roles': roles});
    expect(of('PrivateEstate', [Roles.estateManager]).isEstateStaff, isTrue);
    expect(of('PrivateEstate', ['Citizen']).isEstateStaff, isFalse);
    expect(of('StateMinistry', [Roles.administrator]).isEstateStaff, isFalse);
  });

  test('role labels read as plain words', () {
    expect(Roles.label(Roles.surveyOfficer), 'Surveyor');
    expect(Roles.label(Roles.approver), 'Owner or director');
  });

  test('a plot shows no payment standing to people who may not see it', () {
    expect(Land.fromJson(sold).state, PlotState.paying);
    expect(Land.fromJson({...sold, 'standing': null}).state, PlotState.held);
    expect(Land.fromJson(free).state, PlotState.available);
  });

  test('money is read the way people type it', () {
    expect(readMoney('₦1,250,000'), 1250000);
    expect(readMoney('abc'), isNull);
    expect(naira(1250000), '₦1,250,000');
  });
}
