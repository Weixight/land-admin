using LandAdmin.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace LandAdmin.Infrastructure.Identity;

/// <summary>One account per person across every tenant they deal with.</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public AppUser()
    {
        Id = Guid.CreateVersion7();
        SecurityStamp = Guid.NewGuid().ToString();
    }

    public string FullName { get; set; } = "";
    public KycStatus KycStatus { get; set; } = KycStatus.NotStarted;

    /// <summary>Platform operators can create and deactivate tenants. Not a tenant role.</summary>
    public bool IsPlatformAdmin { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
