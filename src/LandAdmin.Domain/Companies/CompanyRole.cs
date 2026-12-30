namespace LandAdmin.Domain.Companies;

/// <summary>
/// The nine roles in the product specification. Someone can hold more than one.
/// </summary>
public enum CompanyRole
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

public static class CompanyRoles
{
    /// <summary>Roles a member of the public may take on by themselves. Staff roles are granted by an administrator.</summary>
    public static readonly IReadOnlySet<CompanyRole> SelfService = new HashSet<CompanyRole>
    {
        CompanyRole.Citizen, CompanyRole.LandOwner, CompanyRole.Surveyor, CompanyRole.Lawyer,
    };

    public static bool IsStaff(this CompanyRole role) => !SelfService.Contains(role);
}
