using MudBlazor;

namespace LandAdmin.Portal;

/// <summary>The design's palette. A tenant changes only the primary colour.</summary>
public static class PortalTheme
{
    public const string LandGreen = "#0B6B3A";
    public const string Ink = "#14211A";
    public const string BeaconGold = "#F2B84B";

    public static MudTheme For(string? tenantPrimary) => new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = string.IsNullOrWhiteSpace(tenantPrimary) ? LandGreen : tenantPrimary,
            Secondary = BeaconGold,
            TextPrimary = Ink,
            AppbarBackground = string.IsNullOrWhiteSpace(tenantPrimary) ? LandGreen : tenantPrimary,
            Background = "#F6F8F5",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = ["Inter", "system-ui", "sans-serif"] },
            H4 = new H4Typography { FontFamily = ["Space Grotesk", "Inter", "sans-serif"], FontWeight = "600" },
            H5 = new H5Typography { FontFamily = ["Space Grotesk", "Inter", "sans-serif"], FontWeight = "600" },
            H6 = new H6Typography { FontFamily = ["Space Grotesk", "Inter", "sans-serif"], FontWeight = "600" },
        },
    };
}
