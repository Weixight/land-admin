namespace LandAdmin.Infrastructure.Identity;

/// <summary>A one-time code sent by SMS to confirm a phone number. Stored as a hash.</summary>
public sealed class PhoneOtp
{
    public const int MaxAttempts = 5;

    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public string PhoneNumber { get; set; } = "";
    public string CodeHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
}
