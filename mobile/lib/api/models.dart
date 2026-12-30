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
  });

  final String id;
  final String fullName;
  final String email;
  final String? phoneNumber;
  final bool phoneConfirmed;
  final String kycStatus;

  String get firstName => fullName.trim().split(RegExp(r'\s+')).first;

  factory UserProfile.fromJson(Map<String, dynamic> j) => UserProfile(
        id: j['id'] as String,
        fullName: j['fullName'] as String,
        email: j['email'] as String,
        phoneNumber: j['phoneNumber'] as String?,
        phoneConfirmed: j['phoneConfirmed'] as bool,
        kycStatus: j['kycStatus'] as String,
      );

  Map<String, dynamic> toJson() => {
        'id': id,
        'fullName': fullName,
        'email': email,
        'phoneNumber': phoneNumber,
        'phoneConfirmed': phoneConfirmed,
        'kycStatus': kycStatus,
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

/// The company, with the roles the signed-in person holds in it.
class Workspace {
  const Workspace({required this.company, required this.roles});

  /// The company's name.
  final String company;
  final List<String> roles;

  bool hasRole(String role) => roles.contains(role);
  bool hasAnyRole(List<String> any) => any.any(roles.contains);

  /// Someone without a staff role is a subscriber, who sees only their own land.
  bool get isStaff => hasAnyRole(Roles.staff);

  factory Workspace.fromJson(Map<String, dynamic> j) => Workspace(
        // A phone signed in before the app belonged to one company still holds the old name for it.
        company: ((j['company'] ?? j['tenant']) as Map<String, dynamic>)['name'] as String,
        roles: (j['roles'] as List).cast<String>(),
      );

  Map<String, dynamic> toJson() => {
        'company': {'name': company},
        'roles': roles,
      };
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
