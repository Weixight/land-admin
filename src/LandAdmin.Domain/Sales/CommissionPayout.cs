using LandAdmin.Domain.Common;

namespace LandAdmin.Domain.Sales;

/// <summary>The part of a payout that is for one sale.</summary>
public sealed class PayoutPart
{
    private PayoutPart() { }

    internal PayoutPart(Guid allocationId, decimal amount) => (AllocationId, Amount) = (allocationId, amount);

    public Guid AllocationId { get; private set; }
    public decimal Amount { get; private set; }
}

/// <summary>
/// Commission the company says it has paid a realtor, for one sale or several at once. The app only records it. Like a
/// payment, it is never edited or deleted: a wrong one is voided, with the reason, and entered again.
/// </summary>
public sealed class CommissionPayout : Entity
{
    private readonly List<PayoutPart> _parts = [];

    private CommissionPayout() { }

    /// <param name="id">Chosen by the caller, so sending the same payout twice stores it once.</param>
    public CommissionPayout(Guid id, Guid realtorId, Guid recordedByUserId, IEnumerable<(Guid AllocationId, decimal Amount)> parts, DateOnly paidOn,
        PaymentMethod method, string? reference, string? paidFrom, string? note)
    {
        foreach (var (allocationId, amount) in parts)
        {
            if (amount <= 0) throw new ArgumentException("Each amount must be more than zero.", nameof(parts));
            _parts.Add(new PayoutPart(allocationId, amount));
        }
        if (_parts.Count == 0) throw new ArgumentException("A payout needs at least one sale.", nameof(parts));
        if (reference is null && Payment.NeedsReference(method)) throw new ArgumentException("This payout needs its reference.", nameof(reference));
        Id = id;
        RealtorId = realtorId;
        RecordedByUserId = recordedByUserId;
        Amount = _parts.Sum(p => p.Amount);
        PaidOn = paidOn;
        Method = method;
        Reference = reference;
        PaidFrom = paidFrom;
        Note = note;
    }

    public Guid RealtorId { get; private set; }
    public Guid RecordedByUserId { get; private set; }

    /// <summary>The total of its parts, in naira.</summary>
    public decimal Amount { get; private set; }
    public DateOnly PaidOn { get; private set; }
    public PaymentMethod Method { get; private set; }
    public string? Reference { get; private set; }

    /// <summary>The company's account the money left.</summary>
    public string? PaidFrom { get; private set; }
    public string? Note { get; private set; }
    public IReadOnlyList<PayoutPart> Parts => _parts;

    public DateTimeOffset? VoidedAt { get; private set; }
    public Guid? VoidedByUserId { get; private set; }
    public string? VoidReason { get; private set; }

    public void Void(Guid userId, string reason, DateTimeOffset at)
    {
        if (VoidedAt is not null) throw new InvalidOperationException("This payout is already voided.");
        (VoidedByUserId, VoidReason, VoidedAt) = (userId, reason, at);
    }
}
