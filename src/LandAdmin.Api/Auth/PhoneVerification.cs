using System.Security.Cryptography;
using LandAdmin.Infrastructure.Identity;
using LandAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Api.Auth;

internal sealed class PhoneVerification(LandAdminDbContext db, ISmsSender sms, TimeProvider clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Resend = TimeSpan.FromSeconds(60);

    public enum SendResult { Sent, TooSoon, NoPhone }
    public enum VerifyResult { Verified, Invalid, Expired, TooManyAttempts }

    public async Task<SendResult> SendCodeAsync(AppUser user, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(user.PhoneNumber)) return SendResult.NoPhone;
        var now = clock.GetUtcNow();

        var last = await db.PhoneOtps.Where(o => o.UserId == user.Id).OrderByDescending(o => o.CreatedAt).FirstOrDefaultAsync(ct);
        if (last is not null && now - last.CreatedAt < Resend) return SendResult.TooSoon;

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        db.PhoneOtps.Add(new PhoneOtp
        {
            UserId = user.Id,
            PhoneNumber = user.PhoneNumber,
            CodeHash = TokenService.Hash(user.Id + ":" + code),
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
        });
        await db.SaveChangesAsync(ct);
        await sms.SendAsync(user.PhoneNumber, $"Your land administration verification code is {code}. It expires in 10 minutes.", ct);
        return SendResult.Sent;
    }

    public async Task<VerifyResult> VerifyAsync(AppUser user, string code, CancellationToken ct)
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
        var expected = Convert.FromHexString(otp.CodeHash);
        var actual = Convert.FromHexString(TokenService.Hash(user.Id + ":" + code.Trim()));
        if (!CryptographicOperations.FixedTimeEquals(expected, actual))
        {
            await db.SaveChangesAsync(ct);
            return VerifyResult.Invalid;
        }

        otp.ConsumedAt = now;
        user.PhoneNumberConfirmed = true;
        await db.SaveChangesAsync(ct);
        return VerifyResult.Verified;
    }
}
