import 'package:flutter/foundation.dart';
import 'package:go_router/go_router.dart';

import 'screens/account_screens.dart';
import 'screens/allot_screen.dart';
import 'screens/home_screen.dart';
import 'screens/land_screen.dart';
import 'screens/login_screen.dart';
import 'screens/more_screen.dart';
import 'screens/my_land_screen.dart';
import 'screens/sales/allocations_screen.dart';
import 'screens/sales/overdue_screen.dart';
import 'screens/sales/payments_screen.dart';
import 'screens/sales/realtors_screen.dart';
import 'screens/sales/record_payment_screen.dart';
import 'screens/sales/subscribers_screen.dart';
import 'screens/shell.dart';
import 'screens/survey/capture_screen.dart';
import 'screens/survey/corner_screen.dart';
import 'screens/survey/new_plan_screen.dart';
import 'screens/survey/plan_screen.dart';
import 'screens/survey/receiver_screen.dart';
import 'screens/survey/review_screen.dart';
import 'screens/survey/survey_hub_screen.dart';
import 'screens/survey/survey_screen.dart';
import 'screens/team_screen.dart';
import 'state/session.dart';

GoRouter buildRouter(Session session) => GoRouter(
      refreshListenable: session,
      initialLocation: '/',
      redirect: (context, state) {
        const public = {'/login', '/register'};
        // Pages any signed-in person may open. The rest are for the company's staff.
        const personal = {'/', '/my-land', '/verify-phone'};
        final at = state.matchedLocation;
        if (!session.isSignedIn) return public.contains(at) ? null : '/login';
        if (public.contains(at)) return '/';
        if (!personal.contains(at) && session.workspace == null) return '/';
        return null;
      },
      routes: [
        GoRoute(path: '/', builder: (_, _) => const StartScreen()),
        GoRoute(path: '/login', builder: (_, _) => const LoginScreen()),
        GoRoute(path: '/register', builder: (_, _) => const RegisterScreen()),
        GoRoute(path: '/verify-phone', builder: (_, _) => const VerifyPhoneScreen()),
        GoRoute(path: '/my-land', builder: (_, _) => const MyLandScreen()),
        StatefulShellRoute.indexedStack(
          builder: (_, _, shell) => EstateShell(shell),
          branches: [
            StatefulShellBranch(routes: [GoRoute(path: '/home', builder: (_, _) => const HomeScreen())]),
            StatefulShellBranch(routes: [
              GoRoute(path: '/land', builder: (_, s) => LandScreen(estateId: s.uri.queryParameters['estate'], plotId: s.uri.queryParameters['plot'])),
            ]),
            StatefulShellBranch(routes: [GoRoute(path: '/survey', builder: (_, _) => const SurveyHubScreen())]),
            StatefulShellBranch(routes: [GoRoute(path: '/payments', builder: (_, _) => const PaymentsScreen())]),
            StatefulShellBranch(routes: [
              GoRoute(path: '/more', builder: (_, _) => const MoreScreen(), routes: [
                GoRoute(path: 'subscribers', builder: (_, _) => const SubscribersScreen()),
                GoRoute(path: 'allocations', builder: (_, s) => AllocationsScreen(key: ValueKey(s.uri.query), status: s.uri.queryParameters['status'])),
                GoRoute(path: 'overdue', builder: (_, _) => const OverdueScreen()),
                GoRoute(path: 'realtors', builder: (_, _) => const RealtorsScreen()),
                GoRoute(path: 'team', builder: (_, _) => const TeamScreen()),
                GoRoute(path: 'account', builder: (_, _) => const AccountScreen()),
              ]),
            ]),
          ],
        ),
        GoRoute(path: '/land/:id/allot', builder: (_, s) => AllotScreen(landId: s.pathParameters['id']!)),
        GoRoute(path: '/land/:id/capture', builder: (_, s) => CaptureScreen(landId: s.pathParameters['id']!)),
        GoRoute(path: '/land/:id/review', builder: (_, s) => ReviewScreen(landId: s.pathParameters['id']!)),
        GoRoute(path: '/land/:id/corners', builder: (_, s) => CornerScreen(landId: s.pathParameters['id']!)),
        GoRoute(path: '/receiver', builder: (_, s) => ReceiverScreen(next: s.uri.queryParameters['next'])),
        GoRoute(path: '/surveys/:id', builder: (_, s) => SurveyScreen(surveyId: s.pathParameters['id']!)),
        GoRoute(path: '/plans/new', builder: (_, s) => NewPlanScreen(landId: s.uri.queryParameters['land'])),
        GoRoute(path: '/plans/:id', builder: (_, s) => PlanScreen(planId: s.pathParameters['id']!)),
        GoRoute(path: '/record-payment', builder: (_, s) => RecordPaymentScreen(allocationId: s.uri.queryParameters['allocation'])),
        GoRoute(path: '/realtors/:id', builder: (_, s) => RealtorScreen(realtorId: s.pathParameters['id']!)),
        GoRoute(path: '/subscribers/:id', builder: (_, s) => SubscriberScreen(subscriberId: s.pathParameters['id']!)),
      ],
    );
