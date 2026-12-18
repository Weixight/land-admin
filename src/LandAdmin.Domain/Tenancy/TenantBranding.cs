namespace LandAdmin.Domain.Tenancy;

/// <summary>What a tenant changes about the app's look: names, seal and primary colour only.</summary>
public sealed class TenantBranding
{
    public string AppName { get; set; } = "";
    public string? GovernmentName { get; set; }
    public string AgencyName { get; set; } = "";
    public string Seal { get; set; } = "";
    public string Tagline { get; set; } = "";
    public string PrimaryColor { get; set; } = "#0B6B3A";
}
