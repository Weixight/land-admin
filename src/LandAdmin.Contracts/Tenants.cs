namespace LandAdmin.Contracts;

public static class TenantHeader
{
    /// <summary>Every tenant-scoped API call names its tenant by slug in this header.</summary>
    public const string Name = "X-Tenant";
}

public sealed record BrandingDto(string AppName, string? GovernmentName, string AgencyName, string Seal, string Tagline, string PrimaryColor);
public sealed record TenantDto(Guid Id, string Slug, string Name, string Kind, BrandingDto Branding, string? ParentStateSlug);
public sealed record CreateTenantRequest(string Slug, string Name, string Kind, BrandingDto Branding, string? ParentStateSlug, string AdministratorEmail);

/// <summary>A tenant the signed-in user belongs to, with their roles there. Drives the workspace switch on Home.</summary>
public sealed record WorkspaceDto(TenantDto Tenant, IReadOnlyList<string> Roles);

public sealed record MemberDto(Guid UserId, string FullName, string Email, IReadOnlyList<string> Roles);
public sealed record GrantRoleRequest(string Email, string Role);
public sealed record JoinTenantRequest(string Role);

/// <summary>One line of a tenant's audit trail, newest first.</summary>
public sealed record AuditEntryDto(DateTimeOffset CreatedAt, Guid? ActorUserId, string? ActorName, string Action, string EntityType, string? EntityId, string? Remarks);
