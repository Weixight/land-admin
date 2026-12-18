using LandAdmin.Api.Common;
using LandAdmin.Api.Tenancy;
using LandAdmin.Contracts;
using LandAdmin.Infrastructure.Identity;
using LandAdmin.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Api.Auth;

internal static class AuthEndpoints
{
    public const string RateLimitPolicy = "auth";

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Auth").RequireRateLimiting(RateLimitPolicy);

        auth.MapPost("/register", Register).AllowAnonymous();
        auth.MapPost("/login", Login).AllowAnonymous();
        auth.MapPost("/refresh", Refresh).AllowAnonymous();
        auth.MapPost("/logout", Logout).RequireAuthorization();
        auth.MapPost("/phone/send-code", SendPhoneCode).RequireAuthorization();
        auth.MapPost("/phone/verify", VerifyPhone).RequireAuthorization();

        app.MapGet("/api/me", Me).WithTags("Auth").RequireAuthorization();
    }

    private static async Task<IResult> Register(RegisterRequest req, UserManager<AppUser> users, TokenService tokens,
        PhoneVerification phone, LandAdminDbContext db, CurrentUser current, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(req.FullName) || req.FullName.Trim().Length < 3) errors["fullName"] = ["Enter your full name."];
        if (string.IsNullOrWhiteSpace(req.Email) || !req.Email.Contains('@')) errors["email"] = ["Enter a valid email address."];
        var phoneNumber = PhoneNumbers.Normalize(req.PhoneNumber);
        if (phoneNumber is null) errors["phoneNumber"] = ["Enter a valid phone number, for example 08031234567 or +2348031234567."];
        if (errors.Count > 0) return Problems.Validation(errors);

        if (await db.Users.AnyAsync(u => u.PhoneNumber == phoneNumber, ct))
            return Problems.Conflict("An account with this phone number already exists.");

        var user = new AppUser
        {
            FullName = req.FullName.Trim(),
            Email = req.Email.Trim(),
            UserName = req.Email.Trim(),
            PhoneNumber = phoneNumber,
        };
        var created = await users.CreateAsync(user, req.Password ?? "");
        if (!created.Succeeded)
        {
            if (created.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
                return Problems.Conflict("An account with this email already exists.");
            return Problems.Validation(created.Errors.GroupBy(e => e.Code.Contains("Password") ? "password" : "account")
                .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
        }

        await phone.SendCodeAsync(user, ct);
        db.AuditEntries.Add(new(null, user.Id, "user.registered", "User", user.Id.ToString()));
        return Results.Ok(await tokens.IssueAsync(user, ct));
    }

    private static async Task<IResult> Login(LoginRequest req, UserManager<AppUser> users, TokenService tokens, CancellationToken ct)
    {
        var user = string.IsNullOrWhiteSpace(req.Email) ? null : await users.FindByEmailAsync(req.Email.Trim());
        if (user is null) return WrongCredentials();

        if (await users.IsLockedOutAsync(user))
            return Results.Problem(statusCode: StatusCodes.Status423Locked, title: "Account locked",
                detail: "Too many failed sign-in attempts. Try again in 15 minutes.");

        if (!await users.CheckPasswordAsync(user, req.Password ?? ""))
        {
            await users.AccessFailedAsync(user);
            return WrongCredentials();
        }

        await users.ResetAccessFailedCountAsync(user);
        return Results.Ok(await tokens.IssueAsync(user, ct));
    }

    private static IResult WrongCredentials() => Results.Problem(statusCode: StatusCodes.Status401Unauthorized,
        title: "Sign-in failed", detail: "That email and password do not match an account.");

    private static async Task<IResult> Refresh(RefreshRequest req, TokenService tokens, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.RefreshToken)) return Results.Unauthorized();
        var redeemed = await tokens.RedeemAsync(req.RefreshToken, ct);
        return redeemed is { } r ? Results.Ok(await tokens.IssueAsync(r.User, ct)) : Results.Unauthorized();
    }

    private static async Task<IResult> Logout(RefreshRequest req, TokenService tokens, CurrentUser current, CancellationToken ct)
    {
        await tokens.RevokeAsync(current.UserId!.Value, req.RefreshToken ?? "", ct);
        return Results.NoContent();
    }

    private static async Task<IResult> SendPhoneCode(UserManager<AppUser> users, PhoneVerification phone, CurrentUser current, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(current.UserId!.Value.ToString());
        if (user is null) return Results.Unauthorized();
        if (user.PhoneNumberConfirmed) return Problems.Conflict("This phone number is already confirmed.");

        return await phone.SendCodeAsync(user, ct) switch
        {
            PhoneVerification.SendResult.Sent => Results.Accepted(),
            PhoneVerification.SendResult.TooSoon => Results.Problem(statusCode: StatusCodes.Status429TooManyRequests,
                title: "Too soon", detail: "Wait a minute before asking for another code."),
            _ => Problems.BadRequest("Add a phone number to your account first."),
        };
    }

    private static async Task<IResult> VerifyPhone(VerifyPhoneRequest req, UserManager<AppUser> users, PhoneVerification phone,
        CurrentUser current, LandAdminDbContext db, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(current.UserId!.Value.ToString());
        if (user is null) return Results.Unauthorized();

        var result = await phone.VerifyAsync(user, req.Code ?? "", ct);
        if (result == PhoneVerification.VerifyResult.Verified)
        {
            db.AuditEntries.Add(new(null, user.Id, "user.phone_confirmed", "User", user.Id.ToString()));
            await db.SaveChangesAsync(ct);
            return Results.Ok(user.ToProfile());
        }

        return Problems.Validation("code", result switch
        {
            PhoneVerification.VerifyResult.Expired => "This code has expired. Ask for a new one.",
            PhoneVerification.VerifyResult.TooManyAttempts => "Too many wrong codes. Ask for a new one.",
            _ => "That code is not right.",
        });
    }

    private static async Task<IResult> Me(UserManager<AppUser> users, CurrentUser current)
    {
        var user = await users.FindByIdAsync(current.UserId!.Value.ToString());
        return user is null ? Results.Unauthorized() : Results.Ok(user.ToProfile());
    }
}
