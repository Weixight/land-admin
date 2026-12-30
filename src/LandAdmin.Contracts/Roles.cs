namespace LandAdmin.Contracts;

/// <summary>Role names as they travel over the API. Mirrors LandAdmin.Domain.Companies.CompanyRole.</summary>
public static class RoleNames
{
    public const string Citizen = "Citizen";
    public const string LandOwner = "LandOwner";
    public const string Surveyor = "Surveyor";
    public const string Lawyer = "Lawyer";
    public const string SurveyOfficer = "SurveyOfficer";
    public const string GisOfficer = "GisOfficer";
    public const string EstateManager = "EstateManager";
    public const string Approver = "Approver";
    public const string Administrator = "Administrator";
}
