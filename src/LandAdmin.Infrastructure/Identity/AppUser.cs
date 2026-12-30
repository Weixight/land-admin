using LandAdmin.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace LandAdmin.Infrastructure.Identity;

/// <summary>The account of one member of staff or one subscriber.</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public AppUser()
    {
        Id = Guid.CreateVersion7();
        SecurityStamp = Guid.NewGuid().ToString();
    }

    public string FullName { get; set; } = "";
    public KycStatus KycStatus { get; set; } = KycStatus.NotStarted;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
