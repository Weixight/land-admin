namespace LandAdmin.Application.Common.Security;

/// <summary>Claim names in access tokens, shared by the token issuer and the code that reads them.</summary>
public static class AppClaims
{
    public const string Subject = "sub";
    public const string Email = "email";
    public const string Name = "name";
    public const string PlatformAdmin = "platform_admin";
}
