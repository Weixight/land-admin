using LandAdmin.Domain.Common;

namespace LandAdmin.Domain.Sales;

public enum SubscriberKind { Individual = 1, Organisation = 2 }

/// <summary>What an estate keeps about a subscriber. Only the name and phone are always needed.</summary>
public sealed record SubscriberDetails(
    SubscriberKind Kind, string Name, string Phone, string? Email, string? Address, string? ContactPerson,
    string? NextOfKinName, string? NextOfKinPhone, string? FileNumber);

/// <summary>A person or organisation that buys land from an estate. They don't need an account in the app.</summary>
public sealed class Subscriber : Entity, ITenantOwned
{
    private Subscriber() { }

    public Subscriber(Guid tenantId, SubscriberDetails details)
    {
        TenantId = tenantId;
        Change(details);
    }

    public Guid TenantId { get; private set; }
    public SubscriberKind Kind { get; private set; }
    public string Name { get; private set; } = "";
    public string Phone { get; private set; } = "";
    public string? Email { get; private set; }
    public string? Address { get; private set; }

    /// <summary>Who to speak to at an organisation.</summary>
    public string? ContactPerson { get; private set; }
    public string? NextOfKinName { get; private set; }
    public string? NextOfKinPhone { get; private set; }

    /// <summary>The estate's own number for this subscriber, if it uses one.</summary>
    public string? FileNumber { get; private set; }

    public void Change(SubscriberDetails d) =>
        (Kind, Name, Phone, Email, Address, ContactPerson, NextOfKinName, NextOfKinPhone, FileNumber) =
        (d.Kind, d.Name, d.Phone, d.Email, d.Address, d.ContactPerson, d.NextOfKinName, d.NextOfKinPhone, d.FileNumber);
}
