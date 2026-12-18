using System.Security.Claims;
using System.Text.Json;
using LandAdmin.Client;
using LandAdmin.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace LandAdmin.Web.Infrastructure;

/// <summary>
/// Keeps the API tokens in the encrypted sign-in cookie. Each request loads them into the
/// request's <see cref="ApiSession"/>, refreshing them first when the access token is about to expire.
/// Tokens never reach the browser in readable form.
/// </summary>
public static class WebSession
{
    private const string AuthItem = "la.auth";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan RefreshWindow = TimeSpan.FromMinutes(1);

    public static Task SignInAsync(HttpContext http, AuthResponse auth)
    {
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, auth.User.Id.ToString()),
            new Claim(ClaimTypes.Name, auth.User.FullName),
            new Claim(ClaimTypes.Email, auth.User.Email),
        ], CookieAuthenticationDefaults.AuthenticationScheme);

        var properties = new AuthenticationProperties { IsPersistent = true };
        properties.Items[AuthItem] = JsonSerializer.Serialize(auth, Json);
        return http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), properties);
    }

    public static async Task SignOutAsync(HttpContext http)
    {
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        http.Response.Cookies.Delete(WorkspaceCookie.Name);
    }

    /// <summary>Cookie event: puts the tokens in the ApiSession, refreshing them when they are about to expire.</summary>
    public static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext ctx)
    {
        if (ctx.Properties.Items.TryGetValue(AuthItem, out var raw) is false || raw is null)
        {
            ctx.RejectPrincipal();
            return;
        }

        var auth = JsonSerializer.Deserialize<AuthResponse>(raw, Json)!;
        var services = ctx.HttpContext.RequestServices;
        var session = services.GetRequiredService<ApiSession>();
        session.SignIn(auth);

        if (auth.AccessTokenExpiresAt - DateTimeOffset.UtcNow > RefreshWindow) return;

        var refreshed = await services.GetRequiredService<LandAdminApiClient>().RefreshAsync(ctx.HttpContext.RequestAborted);
        if (refreshed is null)
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        ctx.Properties.Items[AuthItem] = JsonSerializer.Serialize(refreshed, Json);
        ctx.ShouldRenew = true;
    }
}

/// <summary>Remembers which ministry or estate the person is working in.</summary>
public static class WorkspaceCookie
{
    public const string Name = "la_workspace";

    public static string? Read(HttpContext http) => http.Request.Cookies[Name];

    public static void Write(HttpContext http, string slug) =>
        http.Response.Cookies.Append(Name, slug, new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = http.Request.IsHttps,
            MaxAge = TimeSpan.FromDays(180),
        });
}
