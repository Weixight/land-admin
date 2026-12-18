namespace LandAdmin.Api.Auth;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; set; } = "land-admin";
    public string Audience { get; set; } = "land-admin";

    /// <summary>HMAC key, at least 32 characters. Set it from a secret store, never in appsettings for production.</summary>
    public string SigningKey { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;
}

internal static class AppClaims
{
    public const string Subject = "sub";
    public const string Email = "email";
    public const string Name = "name";
    public const string PlatformAdmin = "platform_admin";
}
