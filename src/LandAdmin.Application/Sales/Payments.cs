using LandAdmin.Application.Audit;
using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Files;
using LandAdmin.Contracts;
using LandAdmin.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Sales;

/// <summary>Records of money received for land, with who paid it and the payment reference. Nothing is collected online.</summary>
public sealed class Payments(
    IApplicationDbContext db, ICurrentUser current, IIdentityService identity,
    Allocations allocations, Commissions commissions, FileStore files, AuditLog audit, TimeProvider clock)
{
    /// <param name="search">Part of a payment reference, a payer's or subscriber's name, or the land.</param>
    public async Task<Result<IReadOnlyList<PaymentDto>>> ListAsync(string? search, string? method, DateOnly? from, DateOnly? to, int? skip, int? take, CancellationToken ct)
    {
        var found = Matching(search, method, from, to);
        if (found.Error is { } error) return error;
        return new Result<IReadOnlyList<PaymentDto>>(
            await ToDtosAsync(found.Value!.OrderByDescending(p => p.PaidOn).ThenByDescending(p => p.CreatedAt).ThenBy(p => p.Id).Page(skip, take), ct), null);
    }

    /// <summary>How many payments a search finds, and what they come to. Cancelled payments are not counted.</summary>
    public async Task<Result<PaymentTotalDto>> TotalAsync(string? search, string? method, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var found = Matching(search, method, from, to);
        if (found.Error is { } error) return error;
        var counted = found.Value!.Where(p => p.VoidedAt == null);
        return new PaymentTotalDto(await counted.CountAsync(ct), await counted.SumAsync(p => p.Amount, ct));
    }

    private Result<IQueryable<Payment>> Matching(string? search, string? method, DateOnly? from, DateOnly? to)
    {
        IQueryable<Payment> found = db.Payments;
        if (search.Clean() is { } text)
        {
            var land = LandSearch.Matching(db, text).Select(l => l.Id);
            found = found.Where(p => p.Reference!.Contains(text) || p.Payer.Name.Contains(text) || db.Allocations.Any(a => a.Id == p.AllocationId
                && (db.Subscribers.Any(s => s.Id == a.SubscriberId && s.Name.Contains(text)) || a.Parcels.Any(x => land.Contains(x.LandUnitId)))));
        }
        if (method.Clean() is { } named)
        {
            if (!Enum.TryParse<PaymentMethod>(named, ignoreCase: true, out var wanted) || !Enum.IsDefined(wanted)) return Error.Validation("method", "Unknown payment method.");
            found = found.Where(p => p.Method == wanted);
        }
        if (from is not null) found = found.Where(p => p.PaidOn >= from);
        if (to is not null) found = found.Where(p => p.PaidOn <= to);
        return new Result<IQueryable<Payment>>(found, null);
    }

    public async Task<Result<AllocationDetailDto>> OfAllocationAsync(Guid allocationId, CancellationToken ct)
    {
        var allocation = await allocations.GetAsync(allocationId, ct);
        if (allocation.Error is { } error) return error;
        return new AllocationDetailDto(allocation.Value!, await ToDtosAsync(
            db.Payments.Where(p => p.AllocationId == allocationId).OrderBy(p => p.PaidOn).ThenBy(p => p.CreatedAt), ct),
            (await commissions.OfSalesAsync(db.Allocations.Where(a => a.Id == allocationId), ct)).SingleOrDefault());
    }

    public async Task<Result<PaymentDto>> GetAsync(Guid id, CancellationToken ct) =>
        await db.Payments.AnyAsync(p => p.Id == id, ct) ? await OneAsync(id, ct) : NoPayment();

    public async Task<Result<PaymentDto>> RecordAsync(Guid allocationId, RecordPaymentRequest req, CancellationToken ct)
    {
        if (current.UserId is not { } userId) return Error.Unauthorized();
        if (req.Id == Guid.Empty) return Error.Validation("id", "The payment needs an id.");
        var allocation = await db.Allocations.FirstOrDefaultAsync(a => a.Id == allocationId, ct);
        if (allocation is null) return Allocations.NoAllocation();

        var stored = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == req.Id, ct);
        if (stored is not null)
            return stored.AllocationId == allocationId && stored.RecordedByUserId == userId ? await OneAsync(stored.Id, ct) : Error.Conflict("That payment id is already used.");

        if (allocation.Status == AllocationStatus.Cancelled) return Error.Conflict("This allocation is cancelled, so it can't take payments.");
        if (req.Amount <= 0 || !Money.IsValid(req.Amount)) return Error.Validation("amount", "Give the amount in naira, more than zero, with up to two decimals.");
        if (req.PaidOn > clock.Today()) return Error.Validation("paidOn", "The payment date can't be in the future.");
        if (req.PaidOn.Year < 1960) return Error.Validation("paidOn", "Check the payment date.");
        if (!Enum.TryParse<PaymentMethod>(req.Method, ignoreCase: true, out var method) || !Enum.IsDefined(method))
            return Error.Validation("method", "Choose bank transfer, bank deposit, cheque, POS, cash or other.");
        var reference = req.Reference.Clean();
        if (reference is null && Payment.NeedsReference(method)) return Error.Validation("reference", "Give the transfer, teller, cheque or POS reference.");
        if (reference?.Length > 100) return Error.Validation("reference", "The reference can be up to 100 characters.");
        if (ToPayer(req.Payer) is var payer && payer.Error is { } wrong) return wrong;
        var (into, note) = (req.ReceivedInto.Clean(), req.Note.Clean());
        if (into?.Length > 200) return Error.Validation("receivedInto", "The receiving account can be up to 200 characters.");
        if (note?.Length > 1000) return Error.Validation("note", "The note can be up to 1,000 characters.");
        if (req.EvidenceFileId is { } fileId && !await files.CanAttachAsync(fileId, ct)) return Error.Validation("evidenceFileId", "Upload the teller or receipt first.");

        // Marks the allocation as changed before checking, so two payments at once can't both use up the balance.
        allocation.Touch();
        if (reference is not null && !req.AllowRepeatedReference
            && await db.Payments.Where(p => p.Reference == reference && p.VoidedAt == null).Select(p => new { p.Amount, p.PaidOn, p.Payer.Name }).FirstOrDefaultAsync(ct) is { } same)
            return Error.Conflict($"Reference {reference} is already on a payment of {Money.Naira(same.Amount)} by {same.Name} on {same.PaidOn:d MMM yyyy}.");
        var balance = allocation.Price - await allocations.PaidAsync(allocationId, ct);
        if (req.Amount > balance && !req.AllowOverpayment)
            return Error.Conflict($"This is more than the {Money.Naira(Math.Max(0, balance))} still owed.");

        var payment = new Payment(req.Id, allocationId, userId, req.Amount, req.PaidOn, method, reference, payer.Value!, into, note, req.EvidenceFileId);
        db.Payments.Add(payment);
        audit.Record("payment.recorded", "Payment", payment.Id.ToString(), $"{Money.Naira(payment.Amount)} by {payment.Payer.Name}, {method}{(reference is null ? "" : $" {reference}")}");
        return await SaveAsync(payment.Id, ct);
    }

    public async Task<Result<PaymentDto>> VoidAsync(Guid id, VoidPaymentRequest req, CancellationToken ct)
    {
        if (current.UserId is not { } userId) return Error.Unauthorized();
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (payment is null) return NoPayment();
        if (payment.VoidedAt is not null) return Error.Conflict("This payment is already voided.");
        if (req.Reason.Clean() is not { Length: <= 1000 } reason) return Error.Validation("reason", "Say why it is voided, in up to 1,000 characters.");

        (await db.Allocations.SingleAsync(a => a.Id == payment.AllocationId, ct)).Touch();
        payment.Void(userId, reason, clock.GetUtcNow());
        audit.Record("payment.voided", "Payment", id.ToString(), $"{Money.Naira(payment.Amount)} by {payment.Payer.Name}: {reason}");
        return await SaveAsync(id, ct);
    }

    public async Task<Result<FileContent>> EvidenceAsync(Guid id, CancellationToken ct) =>
        await db.Payments.Where(p => p.Id == id).Select(p => p.EvidenceFileId).FirstOrDefaultAsync(ct) is { } fileId
            ? await files.ReadAsync(fileId, ct)
            : Error.NotFound("This payment has no file attached.");

    private static Error NoPayment() => Error.NotFound("No such payment here.");

    private static Result<Payer> ToPayer(PayerDto? p)
    {
        if (p?.Name.Clean() is not { Length: <= 200 } name) return Error.Validation("payer", "Give the payer's name in up to 200 characters.");
        string? phone = null;
        if (p.Phone.Clean() is { } typed && (phone = PhoneNumbers.Normalize(typed)) is null) return Error.Validation("payer", "The payer's phone number is not right.");
        var payer = new Payer(name, phone, p.Email.Clean(), p.Relationship.Clean(), p.Bank.Clean(), p.AccountName.Clean());
        if (payer.Email?.Length > 254 || payer.Relationship?.Length > 60 || payer.Bank?.Length > 120 || payer.AccountName?.Length > 200)
            return Error.Validation("payer", "One of the payer's details is too long.");
        return payer;
    }

    private async Task<Result<PaymentDto>> SaveAsync(Guid id, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict("Someone else changed this allocation just now. Refresh and try again.");
        }
        return await OneAsync(id, ct);
    }

    private async Task<PaymentDto> OneAsync(Guid id, CancellationToken ct) => (await ToDtosAsync(db.Payments.Where(p => p.Id == id), ct))[0];

    private async Task<IReadOnlyList<PaymentDto>> ToDtosAsync(IQueryable<Payment> query, CancellationToken ct)
    {
        var payments = await query.AsNoTracking().ToListAsync(ct);
        var allocationIds = payments.Select(p => p.AllocationId).Distinct().ToList();
        var about = await db.Allocations.Where(a => allocationIds.Contains(a.Id)).Select(a => new
        {
            a.Id,
            a.SubscriberId,
            Subscriber = db.Subscribers.Where(s => s.Id == a.SubscriberId).Select(s => s.Name).First(),
            Lands = db.LandUnits.Where(l => a.Parcels.Any(p => p.LandUnitId == l.Id)).OrderBy(l => l.Reference).Select(l => l.Reference).ToList(),
        }).ToDictionaryAsync(a => a.Id, ct);
        var staff = payments.Select(p => p.RecordedByUserId).Concat(payments.Select(p => p.VoidedByUserId).OfType<Guid>()).Distinct().ToList();
        var names = (await identity.FindManyAsync(staff, ct)).ToDictionary(u => u.Id, u => u.FullName);
        return payments.Select(p => new PaymentDto(p.Id, p.AllocationId, about[p.AllocationId].SubscriberId, about[p.AllocationId].Subscriber, about[p.AllocationId].Lands, p.Amount, p.PaidOn,
            p.Method.ToString(), p.Reference, new PayerDto(p.Payer.Name, p.Payer.Phone, p.Payer.Email, p.Payer.Relationship, p.Payer.Bank, p.Payer.AccountName),
            p.ReceivedInto, p.Note, p.EvidenceFileId is not null, p.CreatedAt, names.GetValueOrDefault(p.RecordedByUserId),
            p.VoidedAt, p.VoidedByUserId is { } by ? names.GetValueOrDefault(by) : null, p.VoidReason)).ToList();
    }
}
