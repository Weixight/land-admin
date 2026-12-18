using LandAdmin.Domain.Tenancy;

namespace LandAdmin.Infrastructure.Seeding;

/// <summary>
/// Demonstration tenants matching the prototype: the Oyo State ministry, a neutral state for
/// demos that must not carry a real government's name, and a private estate under Oyo.
/// All names here are demo data.
/// </summary>
public static class DemoData
{
    public const string OyoSlug = "oyo";
    public const string DemoStateSlug = "demo-state";
    public const string GreenfieldSlug = "greenfield-estate";

    public static Tenant Oyo() => new(OyoSlug, "Oyo State Ministry of Lands", TenantKind.StateMinistry, new TenantBranding
    {
        AppName = "OYO LAND",
        GovernmentName = "OYO STATE GOVERNMENT",
        AgencyName = "Oyo State Land Administration",
        Seal = "OY",
        Tagline = "Official mobile access to Oyo State land services.",
    });

    public static Tenant DemoState() => new(DemoStateSlug, "State Ministry of Lands (demo)", TenantKind.StateMinistry, new TenantBranding
    {
        AppName = "LAND ADMIN",
        GovernmentName = "STATE GOVERNMENT",
        AgencyName = "State Land Administration",
        Seal = "LA",
        Tagline = "Official mobile access to state land services.",
    });

    public static Tenant Greenfield(Guid parentStateId) => new(GreenfieldSlug, "Greenfield Estate", TenantKind.PrivateEstate, new TenantBranding
    {
        AppName = "GREENFIELD",
        AgencyName = "Greenfield Estate Ltd",
        Seal = "GE",
        Tagline = "Buy and pay for your plot with a verified allocation letter.",
        PrimaryColor = "#1F5F8B",
    }, parentStateId);
}
