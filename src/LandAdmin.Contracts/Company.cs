namespace LandAdmin.Contracts;

/// <summary>The company this installation belongs to. LegalName is the one printed on letters and receipts.</summary>
public sealed record CompanyDto(string Name, string LegalName);
public sealed record SaveCompanyRequest(string Name, string? LegalName);

/// <summary>Whether the app has been set up, for anyone who opens it. NeedsCode says the setup page must ask for the setup code.</summary>
public sealed record SetupStateDto(bool Done, bool NeedsCode, string? CompanyName);

/// <summary>Names the company and creates its first administrator. Works once.</summary>
public sealed record SetUpRequest(string CompanyName, string? LegalName, string FullName, string Email, string PhoneNumber, string Password, string? Code);

/// <summary>The company, and the roles the signed-in person holds in it.</summary>
public sealed record WorkspaceDto(CompanyDto Company, IReadOnlyList<string> Roles);

public sealed record MemberDto(Guid UserId, string FullName, string Email, IReadOnlyList<string> Roles);
public sealed record GrantRoleRequest(string Email, string Role);
public sealed record JoinRequest(string Role);

/// <summary>One line of the company's audit trail, newest first.</summary>
public sealed record AuditEntryDto(DateTimeOffset CreatedAt, Guid? ActorUserId, string? ActorName, string Action, string EntityType, string? EntityId, string? Remarks);
