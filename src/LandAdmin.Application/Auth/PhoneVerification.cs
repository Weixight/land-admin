using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Security;
using LandAdmin.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Auth;

/// <summary>Sends a 6-digit code by SMS and checks it, to confirm a phone number.</summary>
public sealed class PhoneVerification(IApplicationDbContext db, IIdentityService identity, ISmsSender sms, TimeProvider clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Resend = TimeSpan.FromSeconds(60);

    public enum SendResult { Sent, TooSoon, NoPhone }
    public enum VerifyResult { Verified, Invalid, Expired, TooManyAttempts }

    public async Task<SendResult> SendCodeAsync(UserAccount user, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(user.PhoneNumber)) return SendResult.NoPhone;
        var now = clock.GetUtcNow();

        var last = await db.PhoneOtps.Where(o => o.UserId == user.Id).OrderByDescending(o => o.CreatedAt).FirstOrDefaultAsync(ct);
        if (last is not null && now - last.CreatedAt < Resend) return SendResult.TooSoon;

        var code = Secrets.NewSixDigitCode();
        db.PhoneOtps.Add(new PhoneOtp
        {
            UserId = user.Id,
            PhoneNumber = user.PhoneNumber,
            CodeHash = Secrets.Hash(user.Id + ":" + code),
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
        });
        await db.SaveChangesAsync(ct);
        await sms.SendAsync(user.PhoneNumber, $"Your land administration verification code is {code}. It expires in 10 minutes.", ct);
        return SendResult.Sent;
    }

    public async Task<VerifyResult> VerifyAsync(UserAccount user, string code, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var otp = await db.PhoneOtps
            .Where(o => o.UserId == user.Id && o.ConsumedAt == null && o.PhoneNumber == user.PhoneNumber)
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (otp is null) return VerifyResult.Invalid;
        if (otp.ExpiresAt <= now) return VerifyResult.Expired;
        if (otp.Attempts >= PhoneOtp.MaxAttempts) return VerifyResult.TooManyAttempts;

        otp.Attempts++;
        if (!Secrets.HashesEqual(otp.CodeHash, Secrets.Hash(user.Id + ":" + code.Trim())))
        {
            await db.SaveChangesAsync(ct);
            return VerifyResult.Invalid;
        }

        otp.ConsumedAt = now;
        await identity.ConfirmPhoneNumberAsync(user.Id, ct);
        await db.SaveChangesAsync(ct);
        return VerifyResult.Verified;
    }
}
