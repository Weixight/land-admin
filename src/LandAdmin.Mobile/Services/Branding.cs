using LandAdmin.Contracts;

namespace LandAdmin.Mobile.Services;

/// <summary>Applies a tenant's primary colour. Everything else in the design stays the same for every tenant.</summary>
public static class Branding
{
    private static readonly Color DefaultPrimary = Color.FromArgb("#0B6B3A");

    public static void Apply(TenantDto? tenant)
    {
        if (Application.Current is not { } app) return;
        app.Resources["Primary"] = tenant is null ? DefaultPrimary : Color.FromArgb(tenant.Branding.PrimaryColor);
    }
}
