import 'package:go_router/go_router.dart';

import 'screens/home_screen.dart';
import 'screens/land/capture_screen.dart';
import 'screens/land/land_list_screen.dart';
import 'screens/land/land_screen.dart';
import 'screens/land/receiver_screen.dart';
import 'screens/land/review_screen.dart';
import 'screens/land/survey_screen.dart';
import 'screens/login_screen.dart';
import 'screens/register_screen.dart';
import 'screens/team_screen.dart';
import 'screens/verify_phone_screen.dart';
import 'state/session.dart';

GoRouter buildRouter(Session session) => GoRouter(
      refreshListenable: session,
      initialLocation: '/',
      redirect: (context, state) {
        const public = {'/login', '/register'};
        final signedIn = session.isSignedIn;
        final atPublic = public.contains(state.matchedLocation);
        if (!signedIn && !atPublic) return '/login';
        if (signedIn && atPublic) return '/';
        return null;
      },
      routes: [
        GoRoute(path: '/login', builder: (_, _) => const LoginScreen()),
        GoRoute(path: '/register', builder: (_, _) => const RegisterScreen()),
        GoRoute(path: '/verify-phone', builder: (_, _) => const VerifyPhoneScreen()),
        GoRoute(path: '/team', builder: (_, _) => const TeamScreen()),
        GoRoute(path: '/land', builder: (_, _) => const LandListScreen()),
        GoRoute(path: '/land/:id', builder: (_, s) => LandScreen(landId: s.pathParameters['id']!)),
        GoRoute(path: '/land/:id/capture', builder: (_, s) => CaptureScreen(landId: s.pathParameters['id']!)),
        GoRoute(path: '/land/:id/review', builder: (_, s) => ReviewScreen(landId: s.pathParameters['id']!)),
        GoRoute(path: '/receiver', builder: (_, _) => const ReceiverScreen()),
        GoRoute(path: '/surveys/:id', builder: (_, s) => SurveyScreen(surveyId: s.pathParameters['id']!)),
        GoRoute(path: '/', builder: (_, _) => const HomeScreen()),
      ],
    );
