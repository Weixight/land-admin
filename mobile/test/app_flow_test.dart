import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart' show Key, Size;
import 'package:land_admin/main.dart';
import 'package:land_admin/state/session.dart';

import 'fakes.dart';

void main() {
  testWidgets('signing in shows Home with the workspace switch and estates to join', (tester) async {
    final api = FakeApi()
      ..on('POST', '/api/auth/login', (_) => FakeApi.json(authJson(phoneConfirmed: false)))
      ..on('GET', '/api/me/workspaces', (_) => FakeApi.json([{'tenant': oyo, 'roles': ['Citizen']}]))
      ..on('GET', '/api/tenants', (_) => FakeApi.json([oyo, greenfield]));
    final session = Session(MemorySessionStorage());
    tester.view.physicalSize = const Size(1200, 2000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);

    await tester.pumpWidget(LandAdminApp(session: session, storage: MemorySessionStorage(), httpClient: api.client));
    await tester.pumpAndSettle();
    expect(find.text('Sign in'), findsWidgets);

    await tester.enterText(find.byKey(const Key('email')), 'ade@example.com');
    await tester.enterText(find.byKey(const Key('password')), 'Password123');
    await tester.tap(find.byKey(const Key('sign-in')));
    await tester.pumpAndSettle();

    expect(find.text('Welcome, Adebayo'), findsOneWidget);
    expect(find.text('Confirm your phone number'), findsOneWidget);
    expect(find.text('OYO LAND'), findsOneWidget);
    expect(find.text('Greenfield Estate'), findsOneWidget);
    expect(find.text('Join'), findsOneWidget);
  });

  testWidgets('a wrong password shows the reason and stays on sign in', (tester) async {
    final api = FakeApi()..on('POST', '/api/auth/login', (_) => FakeApi.json({'title': 'Sign-in failed', 'detail': 'That email and password do not match an account.'}, 401));
    await tester.pumpWidget(LandAdminApp(session: Session(MemorySessionStorage()), storage: MemorySessionStorage(), httpClient: api.client));
    await tester.pumpAndSettle();

    await tester.enterText(find.byKey(const Key('email')), 'ade@example.com');
    await tester.enterText(find.byKey(const Key('password')), 'wrong');
    await tester.tap(find.byKey(const Key('sign-in')));
    await tester.pumpAndSettle();

    expect(find.text('That email and password do not match an account.'), findsOneWidget);
  });
}
