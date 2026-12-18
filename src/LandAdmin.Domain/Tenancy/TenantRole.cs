namespace LandAdmin.Domain.Tenancy;

/// <summary>
/// The nine roles in the product specification. A user holds roles per tenant, so the same
/// person can be a buyer in an estate and a citizen of a state.
/// </summary>
public enum TenantRole
{
    Citizen = 1,
    LandOwner = 2,
    Surveyor = 3,
    Lawyer = 4,
    SurveyOfficer = 5,
    GisOfficer = 6,
    EstateManager = 7,

    /// <summary>Director, Registrar, Commissioner, Surveyor General; in an estate, the owner or managing director.</summary>
    Approver = 8,
    Administrator = 9,
}

public static class TenantRoles
{
    /// <summary>Roles a member of the public may take on by themselves. Staff roles are granted by a tenant administrator.</summary>
    public static readonly IReadOnlySet<TenantRole> SelfService = new HashSet<TenantRole>
    {
        TenantRole.Citizen, TenantRole.LandOwner, TenantRole.Surveyor, TenantRole.Lawyer,
    };

    public static bool IsStaff(this TenantRole role) => !SelfService.Contains(role);
}
