using LandAdmin.Domain.Common;

namespace LandAdmin.Domain.Sales;

public enum PaymentMethod { BankTransfer = 1, BankDeposit = 2, Cheque = 3, Pos = 4, Cash = 5, Other = 6 }

/// <summary>Who handed over the money, who is often not the subscriber: a spouse, an employer or a cooperative.</summary>
public sealed record Payer(string Name, string? Phone, string? Email, string? Relationship, string? Bank, string? AccountName);

/// <summary>
/// Money an estate says it received for an allocation. The app only records it; nothing is collected online.
/// A payment is never edited or deleted: a wrong one is voided, with the reason, and entered again.
/// </summary>
public sealed class Payment : Entity, ITenantOwned
{
    private Payment() { }

    /// <param name="id">Chosen by the caller, so sending the same payment twice stores it once.</param>
    public Payment(Guid id, Guid tenantId, Guid allocationId, Guid recordedByUserId, decimal amount, DateOnly paidOn,
        PaymentMethod method, string? reference, Payer payer, string? receivedInto, string? note, Guid? evidenceFileId)
    {
        if (amount <= 0) throw new ArgumentException("The amount must be more than zero.", nameof(amount));
        if (reference is null && NeedsReference(method)) throw new ArgumentException("This payment needs its reference.", nameof(reference));
        Id = id;
        TenantId = tenantId;
        AllocationId = allocationId;
        RecordedByUserId = recordedByUserId;
        Amount = amount;
        PaidOn = paidOn;
        Method = method;
        Reference = reference;
        Payer = payer;
        ReceivedInto = receivedInto;
        Note = note;
        EvidenceFileId = evidenceFileId;
    }

    /// <summary>Anything that went through a bank has a reference. Cash and other means may not.</summary>
    public static bool NeedsReference(PaymentMethod method) => method is not (PaymentMethod.Cash or PaymentMethod.Other);

    public Guid TenantId { get; private set; }
    public Guid AllocationId { get; private set; }
    public Guid RecordedByUserId { get; private set; }

    /// <summary>In naira.</summary>
    public decimal Amount { get; private set; }
    public DateOnly PaidOn { get; private set; }
    public PaymentMethod Method { get; private set; }

    /// <summary>The transfer, teller, cheque or POS number.</summary>
    public string? Reference { get; private set; }
    public Payer Payer { get; private set; } = null!;

    /// <summary>The estate's account the money went into.</summary>
    public string? ReceivedInto { get; private set; }
    public string? Note { get; private set; }

    /// <summary>A scan or photo of the teller, cheque or receipt.</summary>
    public Guid? EvidenceFileId { get; private set; }

    public DateTimeOffset? VoidedAt { get; private set; }
    public Guid? VoidedByUserId { get; private set; }
    public string? VoidReason { get; private set; }

    public void Void(Guid userId, string reason, DateTimeOffset at)
    {
        if (VoidedAt is not null) throw new InvalidOperationException("This payment is already voided.");
        (VoidedByUserId, VoidReason, VoidedAt) = (userId, reason, at);
    }
}
