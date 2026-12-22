using LandAdmin.Application.Audit;
using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Contracts;

namespace LandAdmin.Application.Auth;

/// <summary>Sign-up, sign-in, token refresh, sign-out and phone confirmation.</summary>
public sealed class AuthService(
    IIdentityService identity,
    SessionTokens tokens,
    PhoneVerification phone,
    AuditLog audit,
    IApplicationDbContext db,
    ICurrentUser current)
{
    private static readonly Error WrongCredentials =
        new(ErrorKind.Unauthorized, "Sign-in failed", "That email and password do not match an account.");

    public async Task<Result<AuthResponse>> RegisterAsync(RegisterRequest req, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(req.FullName) || req.FullName.Trim().Length < 3) errors["fullName"] = ["Enter your full name."];
        if (string.IsNullOrWhiteSpace(req.Email) || !req.Email.Contains('@')) errors["email"] = ["Enter a valid email address."];
        var phoneNumber = PhoneNumbers.Normalize(req.PhoneNumber);
        if (phoneNumber is null) errors["phoneNumber"] = ["Enter a valid phone number, for example 08031234567 or +2348031234567."];
        if (errors.Count > 0) return Error.Validation(errors);

        if (await identity.PhoneNumberInUseAsync(phoneNumber!, ct))
            return Error.Conflict("An account with this phone number already exists.");

        var created = await identity.CreateAsync(req.FullName.Trim(), req.Email.Trim(), phoneNumber!, req.Password ?? "", ct);
        if (created.Value is not { } user) return created.Error!;

        await phone.SendCodeAsync(user, ct);
        audit.RecordForUser(user.Id, "user.registered");
        return await tokens.IssueAsync(user, ct);
    }

    public async Task<Result<AuthResponse>> LoginAsync(LoginRequest req, CancellationToken ct)
    {
        var user = string.IsNullOrWhiteSpace(req.Email) ? null : await identity.FindByEmailAsync(req.Email.Trim(), ct);
        if (user is null) return WrongCredentials;

        return await identity.CheckPasswordAsync(user.Id, req.Password ?? "", ct) switch
        {
            PasswordCheck.Ok => await tokens.IssueAsync(user, ct),
            PasswordCheck.LockedOut => new Error(ErrorKind.Locked, "Account locked", "Too many failed sign-in attempts. Try again in 15 minutes."),
            _ => WrongCredentials,
        };
    }

    public async Task<Result<AuthResponse>> RefreshAsync(RefreshRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.RefreshToken)) return Error.Unauthorized();
        var user = await tokens.RedeemAsync(req.RefreshToken, ct);
        return user is null ? Error.Unauthorized() : await tokens.IssueAsync(user, ct);
    }

    public async Task<Result> LogoutAsync(RefreshRequest req, CancellationToken ct)
    {
        if (current.UserId is not { } userId) return Error.Unauthorized();
        await tokens.RevokeAsync(userId, req.RefreshToken ?? "", ct);
        return Result.Ok();
    }

    public async Task<Result<UserProfile>> MeAsync(CancellationToken ct) =>
        await CurrentAccountAsync(ct) is { } user ? user.ToProfile() : Error.Unauthorized();

    public async Task<Result> SendPhoneCodeAsync(CancellationToken ct)
    {
        if (await CurrentAccountAsync(ct) is not { } user) return Error.Unauthorized();
        if (user.PhoneConfirmed) return Error.Conflict("This phone number is already confirmed.");

        return await phone.SendCodeAsync(user, ct) switch
        {
            PhoneVerification.SendResult.Sent => Result.Ok(),
            PhoneVerification.SendResult.TooSoon => new Error(ErrorKind.TooManyRequests, "Too soon", "Wait a minute before asking for another code."),
            _ => Error.BadRequest("Add a phone number to your account first."),
        };
    }

    public async Task<Result<UserProfile>> VerifyPhoneAsync(VerifyPhoneRequest req, CancellationToken ct)
    {
        if (await CurrentAccountAsync(ct) is not { } user) return Error.Unauthorized();

        var result = await phone.VerifyAsync(user, req.Code ?? "", ct);
        if (result != PhoneVerification.VerifyResult.Verified)
            return Error.Validation("code", result switch
            {
                PhoneVerification.VerifyResult.Expired => "This code has expired. Ask for a new one.",
                PhoneVerification.VerifyResult.TooManyAttempts => "Too many wrong codes. Ask for a new one.",
                _ => "That code is not right.",
            });

        audit.RecordForUser(user.Id, "user.phone_confirmed");
        await db.SaveChangesAsync(ct);
        return (user with { PhoneConfirmed = true }).ToProfile();
    }

    private async Task<UserAccount?> CurrentAccountAsync(CancellationToken ct) =>
        current.UserId is { } id ? await identity.FindByIdAsync(id, ct) : null;
}
