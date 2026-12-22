using LandAdmin.Application.Common.Models;
using LandAdmin.Contracts;
using LandAdmin.Domain.Tenancy;

namespace LandAdmin.Application.Common;

internal static class Mapping
{
    public static BrandingDto ToDto(this TenantBranding b) =>
        new(b.AppName, b.GovernmentName, b.AgencyName, b.Seal, b.Tagline, b.PrimaryColor);

    public static TenantBranding ToDomain(this BrandingDto b) => new()
    {
        AppName = b.AppName,
        GovernmentName = b.GovernmentName,
        AgencyName = b.AgencyName,
        Seal = b.Seal,
        Tagline = b.Tagline,
        PrimaryColor = b.PrimaryColor,
    };

    public static TenantDto ToDto(this Tenant t, string? parentSlug) =>
        new(t.Id, t.Slug, t.Name, t.Kind.ToString(), t.Branding.ToDto(), parentSlug);

    public static UserProfile ToProfile(this UserAccount u) =>
        new(u.Id, u.FullName, u.Email, u.PhoneNumber, u.PhoneConfirmed, u.KycStatus.ToString(), u.IsPlatformAdmin);
}
