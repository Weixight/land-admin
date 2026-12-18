import 'package:go_router/go_router.dart';

import 'screens/home_screen.dart';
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
        GoRoute(path: '/', builder: (_, _) => const HomeScreen()),
      ],
    );
