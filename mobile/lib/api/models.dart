/// Shapes returned by the API. They mirror LandAdmin.Contracts on the server.
library;

class UserProfile {
  const UserProfile({
    required this.id,
    required this.fullName,
    required this.email,
    required this.phoneNumber,
    required this.phoneConfirmed,
    required this.kycStatus,
    required this.isPlatformAdmin,
  });

  final String id;
  final String fullName;
  final String email;
  final String? phoneNumber;
  final bool phoneConfirmed;
  final String kycStatus;
  final bool isPlatformAdmin;

  String get firstName => fullName.trim().split(RegExp(r'\s+')).first;

  factory UserProfile.fromJson(Map<String, dynamic> j) => UserProfile(
        id: j['id'] as String,
        fullName: j['fullName'] as String,
        email: j['email'] as String,
        phoneNumber: j['phoneNumber'] as String?,
        phoneConfirmed: j['phoneConfirmed'] as bool,
        kycStatus: j['kycStatus'] as String,
        isPlatformAdmin: j['isPlatformAdmin'] as bool,
      );

  Map<String, dynamic> toJson() => {
        'id': id,
        'fullName': fullName,
        'email': email,
        'phoneNumber': phoneNumber,
        'phoneConfirmed': phoneConfirmed,
        'kycStatus': kycStatus,
        'isPlatformAdmin': isPlatformAdmin,
      };
}

class AuthResponse {
  const AuthResponse({required this.accessToken, required this.accessTokenExpiresAt, required this.refreshToken, required this.user});

  final String accessToken;
  final DateTime accessTokenExpiresAt;
  final String refreshToken;
  final UserProfile user;

  AuthResponse withUser(UserProfile u) =>
      AuthResponse(accessToken: accessToken, accessTokenExpiresAt: accessTokenExpiresAt, refreshToken: refreshToken, user: u);

  factory AuthResponse.fromJson(Map<String, dynamic> j) => AuthResponse(
        accessToken: j['accessToken'] as String,
        accessTokenExpiresAt: DateTime.parse(j['accessTokenExpiresAt'] as String),
        refreshToken: j['refreshToken'] as String,
        user: UserProfile.fromJson(j['user'] as Map<String, dynamic>),
      );

  Map<String, dynamic> toJson() => {
        'accessToken': accessToken,
        'accessTokenExpiresAt': accessTokenExpiresAt.toIso8601String(),
        'refreshToken': refreshToken,
        'user': user.toJson(),
      };
}

class Branding {
  const Branding({
    required this.appName,
    required this.governmentName,
    required this.agencyName,
    required this.seal,
    required this.tagline,
    required this.primaryColor,
  });

  final String appName;
  final String? governmentName;
  final String agencyName;
  final String seal;
  final String tagline;

  /// Hex colour such as #0B6B3A.
  final String primaryColor;

  factory Branding.fromJson(Map<String, dynamic> j) => Branding(
        appName: j['appName'] as String,
        governmentName: j['governmentName'] as String?,
        agencyName: j['agencyName'] as String,
        seal: j['seal'] as String,
        tagline: j['tagline'] as String,
        primaryColor: j['primaryColor'] as String,
      );

  Map<String, dynamic> toJson() => {
        'appName': appName,
        'governmentName': governmentName,
        'agencyName': agencyName,
        'seal': seal,
        'tagline': tagline,
        'primaryColor': primaryColor,
      };
}

class Tenant {
  const Tenant({required this.id, required this.slug, required this.name, required this.kind, required this.branding, this.parentStateSlug});

  final String id;
  final String slug;
  final String name;

  /// StateMinistry or PrivateEstate.
  final String kind;
  final Branding branding;
  final String? parentStateSlug;

  bool get isEstate => kind == 'PrivateEstate';

  factory Tenant.fromJson(Map<String, dynamic> j) => Tenant(
        id: j['id'] as String,
        slug: j['slug'] as String,
        name: j['name'] as String,
        kind: j['kind'] as String,
        branding: Branding.fromJson(j['branding'] as Map<String, dynamic>),
        parentStateSlug: j['parentStateSlug'] as String?,
      );

  Map<String, dynamic> toJson() => {
        'id': id,
        'slug': slug,
        'name': name,
        'kind': kind,
        'branding': branding.toJson(),
        'parentStateSlug': parentStateSlug,
      };
}

/// A tenant the signed-in person belongs to, with their roles there.
class Workspace {
  const Workspace({required this.tenant, required this.roles});

  final Tenant tenant;
  final List<String> roles;

  bool hasRole(String role) => roles.contains(role);
  bool hasAnyRole(List<String> any) => any.any(roles.contains);

  /// This app is for private estates. A person's other workspaces belong to other apps.
  bool get isEstateStaff => tenant.isEstate && hasAnyRole(Roles.staff);

  factory Workspace.fromJson(Map<String, dynamic> j) => Workspace(
        tenant: Tenant.fromJson(j['tenant'] as Map<String, dynamic>),
        roles: (j['roles'] as List).cast<String>(),
      );

  Map<String, dynamic> toJson() => {'tenant': tenant.toJson(), 'roles': roles};
}

class Member {
  const Member({required this.userId, required this.fullName, required this.email, required this.roles});

  final String userId;
  final String fullName;
  final String email;
  final List<String> roles;

  factory Member.fromJson(Map<String, dynamic> j) => Member(
        userId: j['userId'] as String,
        fullName: j['fullName'] as String,
        email: j['email'] as String,
        roles: (j['roles'] as List).cast<String>(),
      );
}

/// Role names as the API sends them.
abstract final class Roles {
  static const citizen = 'Citizen';
  static const landOwner = 'LandOwner';
  static const surveyor = 'Surveyor';
  static const lawyer = 'Lawyer';
  static const surveyOfficer = 'SurveyOfficer';
  static const gisOfficer = 'GisOfficer';
  static const estateManager = 'EstateManager';
  static const approver = 'Approver';
  static const administrator = 'Administrator';

  static const staff = [surveyOfficer, gisOfficer, estateManager, approver, administrator];

  /// Roles the API lets measure land. The public Surveyor role is not one: an administrator grants Survey officer.
  static const measuresLand = [surveyOfficer, gisOfficer, estateManager, administrator];

  /// Roles that allot land and record payments, and the owner or director, who also sees them.
  static const sells = [estateManager, administrator];
  static const seesSales = [...sells, approver];

  /// Roles that may make a paper plan the land's boundary.
  static const adoptsPlans = [surveyOfficer, estateManager, administrator];

  static String label(String role) => switch (role) {
        landOwner => 'Land owner',
        surveyOfficer => 'Surveyor',
        gisOfficer => 'Mapping officer',
        estateManager => 'Estate manager',
        approver => 'Owner or director',
        _ => role,
      };
}
