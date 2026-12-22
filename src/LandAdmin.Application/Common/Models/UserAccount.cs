using LandAdmin.Domain.Identity;

namespace LandAdmin.Application.Common.Models;

/// <summary>A person's account as the use cases see it. Identity storage stays in Infrastructure.</summary>
public sealed record UserAccount(
    Guid Id,
    string FullName,
    string Email,
    string? PhoneNumber,
    bool PhoneConfirmed,
    KycStatus KycStatus,
    bool IsPlatformAdmin,
    DateTimeOffset? LockoutEnd)
{
    public bool IsLockedOut(DateTimeOffset now) => LockoutEnd is { } end && end > now;
}
