using LandAdmin.Api.Common;
using LandAdmin.Application.Auth;
using LandAdmin.Contracts;

namespace LandAdmin.Api.Endpoints;

internal static class AuthEndpoints
{
    public const string RateLimitPolicy = "auth";

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Auth").RequireRateLimiting(RateLimitPolicy);

        auth.MapPost("/register", async (RegisterRequest req, AuthService svc, CancellationToken ct) =>
            (await svc.RegisterAsync(req, ct)).ToHttp()).AllowAnonymous();

        auth.MapPost("/login", async (LoginRequest req, AuthService svc, CancellationToken ct) =>
            (await svc.LoginAsync(req, ct)).ToHttp()).AllowAnonymous();

        auth.MapPost("/refresh", async (RefreshRequest req, AuthService svc, CancellationToken ct) =>
            (await svc.RefreshAsync(req, ct)).ToHttp()).AllowAnonymous();

        auth.MapPost("/logout", async (RefreshRequest req, AuthService svc, CancellationToken ct) =>
            (await svc.LogoutAsync(req, ct)).ToHttp(Results.NoContent())).RequireAuthorization();

        auth.MapPost("/phone/send-code", async (AuthService svc, CancellationToken ct) =>
            (await svc.SendPhoneCodeAsync(ct)).ToHttp(Results.Accepted())).RequireAuthorization();

        auth.MapPost("/phone/verify", async (VerifyPhoneRequest req, AuthService svc, CancellationToken ct) =>
            (await svc.VerifyPhoneAsync(req, ct)).ToHttp()).RequireAuthorization();

        app.MapGet("/api/me", async (AuthService svc, CancellationToken ct) =>
            (await svc.MeAsync(ct)).ToHttp()).WithTags("Auth").RequireAuthorization();
    }
}
