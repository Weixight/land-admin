import 'package:go_router/go_router.dart';
import 'package:http/http.dart' as http;
import 'package:material_ui/material_ui.dart';
import 'package:provider/provider.dart';

import 'api/api_client.dart';
import 'router.dart';
import 'state/session.dart';
import 'survey/field_store.dart';
import 'survey/phone_gps.dart';
import 'survey/survey_equipment.dart';
import 'theme.dart';
import 'widgets/photo.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  const storage = SecureSessionStorage();
  final session = Session(storage);
  await session.restore();
  runApp(LandAdminApp(session: session, storage: storage));
}

class LandAdminApp extends StatefulWidget {
  const LandAdminApp({super.key, required this.session, required this.storage, this.httpClient, this.phoneGps = const PhoneGps(), this.photos = const PhotoPicker()});

  final Session session;
  final SessionStorage storage;
  final http.Client? httpClient;
  final PhoneGps phoneGps;
  final PhotoPicker photos;

  @override
  State<LandAdminApp> createState() => _LandAdminAppState();
}

class _LandAdminAppState extends State<LandAdminApp> {
  late final ApiClient _api = ApiClient(widget.session, httpClient: widget.httpClient);
  late final GoRouter _router = buildRouter(widget.session);
  late final SurveyEquipment _equipment = SurveyEquipment(widget.storage)..restore();
  late final FieldStore _field = FieldStore(widget.storage, widget.session);

  @override
  void dispose() {
    _equipment.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return MultiProvider(
      providers: [
        ChangeNotifierProvider.value(value: widget.session),
        Provider.value(value: _api),
        ChangeNotifierProvider.value(value: _equipment),
        Provider.value(value: _field),
        Provider.value(value: widget.phoneGps),
        Provider.value(value: widget.photos),
      ],
      child: MaterialApp.router(title: 'Land Admin', debugShowCheckedModeBanner: false, theme: buildTheme(), routerConfig: _router),
    );
  }
}
