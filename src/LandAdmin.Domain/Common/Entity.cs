namespace LandAdmin.Domain.Common;

/// <summary>Base type for every stored record. Ids are time-ordered (UUID v7) so they index well.</summary>
public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.CreateVersion7();
    public DateTimeOffset CreatedAt { get; protected set; } = DateTimeOffset.UtcNow;
}
