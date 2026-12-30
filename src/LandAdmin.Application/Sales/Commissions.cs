using LandAdmin.Application.Audit;
using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Contracts;
using LandAdmin.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Sales;

/// <summary>
/// What realtors earn on the sales they bring, and records of what they were paid. What is earned is worked out from the
/// subscriber's payments each time, so a payment that is cancelled takes its commission back with it.
/// </summary>
public sealed class Commissions(IApplicationDbContext db, ICurrentUser current, IIdentityService identity, AuditLog audit, TimeProvider clock)
{
    private const int MaxParts = 200;

    /// <summary>One sale in figures. Cancelled sales earn nothing, so whatever was paid on them shows as overpaid.</summary>
    internal sealed record Figures(Guid AllocationId, Guid RealtorId, bool Cancelled, decimal Price, CommissionTerms Terms, decimal Earned, decimal Paid)
    {
        public decimal Owed => Math.Max(0, Earned - Paid);
        public decimal Overpaid => Math.Max(0, Paid - Earned);
    }

    public async Task<CommissionTermsDto> TermsAsync(CancellationToken ct) => ToDto((await db.Companies.AsNoTracking().SingleAsync(ct)).Commission);

    public async Task<Result<CommissionTermsDto>> ChangeTermsAsync(CommissionTermsDto req, CancellationToken ct)
    {
        if (!CommissionTerms.IsRate(req.Rate)) return WrongRate("rate");
        if (!Enum.TryParse<CommissionTiming>(req.Timing, ignoreCase: true, out var timing) || !Enum.IsDefined(timing))
            return Error.Validation("timing", "Choose whether commission is earned as the subscriber pays or when the land is fully paid for.");
        var company = await db.Companies.SingleAsync(ct);
        company.ChangeCommission(new CommissionTerms(req.Rate, timing));
        audit.Record("commission.terms_changed", "Company", company.Id.ToString(), $"{req.Rate:0.##}%, {(timing == CommissionTiming.AsPaid ? "earned as the subscriber pays" : "earned when the land is fully paid for")}");
        await db.SaveChangesAsync(ct);
        return ToDto(company.Commission);
    }

    public async Task<CommissionSummaryDto> SummaryAsync(CancellationToken ct)
    {
        var all = await FiguresAsync(db.Allocations.Where(a => a.RealtorId != null), ct);
        return new CommissionSummaryDto(await db.Realtors.CountAsync(ct), all.Sum(f => f.Earned), all.Sum(f => f.Paid), all.Sum(f => f.Owed), all.Sum(f => f.Overpaid));
    }

    /// <summary>The realtor of a new sale and the terms for it: the rate given, or else their own, or else the company's.</summary>
    internal static async Task<Result<(Realtor Realtor, CommissionTerms Terms)>> AgreeAsync(IApplicationDbContext db, Guid realtorId, decimal? rate, CancellationToken ct)
    {
        if (await db.Realtors.FirstOrDefaultAsync(r => r.Id == realtorId, ct) is not { } realtor) return Error.Validation("realtorId", "Choose a realtor from the list.");
        if (!realtor.IsActive) return Error.Conflict($"{realtor.Name} no longer works with the company.");
        if (rate is { } given && !CommissionTerms.IsRate(given)) return WrongRate("commissionRate");
        var usual = (await db.Companies.AsNoTracking().SingleAsync(ct)).Commission;
        return (realtor, usual with { Rate = rate ?? realtor.Rate ?? usual.Rate });
    }

    public async Task<Result<SaleCommissionDto>> NameRealtorAsync(Guid allocationId, NameRealtorRequest req, CancellationToken ct)
    {
        var allocation = await db.Allocations.FirstOrDefaultAsync(a => a.Id == allocationId, ct);
        if (allocation is null) return Allocations.NoAllocation();
        if (allocation.Status == AllocationStatus.Cancelled) return Error.Conflict("This allocation is cancelled, so its realtor can't change.");

        if (allocation.RealtorId == req.RealtorId)
        {
            // Only the rate changes. The timing agreed for this sale stays.
            if (req.Rate is not { } rate || !CommissionTerms.IsRate(rate)) return WrongRate("rate");
            var realtor = await db.Realtors.SingleAsync(r => r.Id == req.RealtorId, ct);
            audit.Record("commission.rate_changed", "Allocation", allocationId.ToString(), $"{realtor.Name}, from {allocation.CommissionRate:0.##}% to {rate:0.##}%");
            allocation.SoldThrough(realtor, allocation.Commission! with { Rate = rate });
        }
        else
        {
            if (await PaidOutAsync(allocationId, ct)) return AlreadyPaidOut();
            var agreed = await AgreeAsync(db, req.RealtorId, req.Rate, ct);
            if (agreed.Error is { } refused) return refused;
            var (realtor, terms) = agreed.Value;
            allocation.SoldThrough(realtor, terms);
            audit.Record("commission.realtor_named", "Allocation", allocationId.ToString(), $"{realtor.Name} at {terms.Rate:0.##}%");
        }
        if (await SaveAsync(ct) is { } error) return error;
        return (await OfSalesAsync(db.Allocations.Where(a => a.Id == allocationId), ct))[0];
    }

    public async Task<Result> RemoveRealtorAsync(Guid allocationId, CancellationToken ct)
    {
        var allocation = await db.Allocations.FirstOrDefaultAsync(a => a.Id == allocationId, ct);
        if (allocation is null) return Allocations.NoAllocation();
        if (allocation.RealtorId is not { } realtorId) return Result.Ok();
        if (await PaidOutAsync(allocationId, ct)) return AlreadyPaidOut();
        allocation.SoldDirectly();
        audit.Record("commission.realtor_removed", "Allocation", allocationId.ToString(), await db.Realtors.Where(r => r.Id == realtorId).Select(r => r.Name).SingleAsync(ct));
        return new Result(await SaveAsync(ct));
    }

    public async Task<Result<PayoutDto>> RecordPayoutAsync(Guid realtorId, RecordPayoutRequest req, CancellationToken ct)
    {
        if (current.UserId is not { } userId) return Error.Unauthorized();
        if (req.Id == Guid.Empty) return Error.Validation("id", "The payout needs an id.");
        if (await db.Realtors.AsNoTracking().FirstOrDefaultAsync(r => r.Id == realtorId, ct) is not { } realtor) return Realtors.NoRealtor();
        var stored = await db.CommissionPayouts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == req.Id, ct);
        if (stored is not null)
            return stored.RealtorId == realtorId && stored.RecordedByUserId == userId ? await OneAsync(stored.Id, ct) : Error.Conflict("That payout id is already used.");

        if (req.Parts is not { Count: >= 1 and <= MaxParts }) return Error.Validation("parts", $"Choose 1 to {MaxParts} sales to pay commission for.");
        if (req.Parts.Select(p => p.AllocationId).Distinct().Count() != req.Parts.Count) return Error.Validation("parts", "The same sale is listed twice.");
        if (!req.Parts.All(p => p.Amount > 0 && Money.IsValid(p.Amount))) return Error.Validation("parts", "Give each amount in naira, more than zero, with up to two decimals.");
        if (req.Parts.Sum(p => p.Amount) > Money.Max) return Error.Validation("parts", "The total is too large.");
        if (req.PaidOn > clock.Today()) return Error.Validation("paidOn", "The date can't be in the future.");
        if (req.PaidOn.Year < 1960) return Error.Validation("paidOn", "Check the date.");
        if (!Enum.TryParse<PaymentMethod>(req.Method, ignoreCase: true, out var method) || !Enum.IsDefined(method))
            return Error.Validation("method", "Choose bank transfer, bank deposit, cheque, POS, cash or other.");
        var (reference, from, note) = (req.Reference.Clean(), req.PaidFrom.Clean(), req.Note.Clean());
        if (reference is null && Payment.NeedsReference(method)) return Error.Validation("reference", "Give the transfer, teller, cheque or POS reference.");
        if (reference?.Length > 100) return Error.Validation("reference", "The reference can be up to 100 characters.");
        if (from?.Length > 200) return Error.Validation("paidFrom", "The account can be up to 200 characters.");
        if (note?.Length > 1000) return Error.Validation("note", "The note can be up to 1,000 characters.");

        var ids = req.Parts.Select(p => p.AllocationId).ToList();
        var sales = await db.Allocations.Where(a => ids.Contains(a.Id) && a.RealtorId == realtorId).ToListAsync(ct);
        if (sales.Count != ids.Count) return Error.Validation("parts", $"One of these sales was not brought by {realtor.Name}.");
        // Marks the sales as changed before checking, so two payouts at once can't both pay what is owed.
        foreach (var sale in sales) sale.Touch();
        if (reference is not null && !req.AllowRepeatedReference
            && await db.CommissionPayouts.Where(p => p.Reference == reference && p.VoidedAt == null).Select(p => new { p.Amount, p.PaidOn }).FirstOrDefaultAsync(ct) is { } same)
            return Error.Conflict($"Reference {reference} is already on a payout of {Money.Naira(same.Amount)} on {same.PaidOn:d MMM yyyy}.");
        var figures = (await FiguresAsync(db.Allocations.Where(a => ids.Contains(a.Id)), ct)).ToDictionary(f => f.AllocationId);
        if (!req.AllowMoreThanOwed && req.Parts.FirstOrDefault(p => p.Amount > figures[p.AllocationId].Owed) is { } over)
            return Error.Conflict($"{Money.Naira(over.Amount)} is more than the {Money.Naira(figures[over.AllocationId].Owed)} owed on one of these sales.");

        var payout = new CommissionPayout(req.Id, realtorId, userId, req.Parts.Select(p => (p.AllocationId, p.Amount)), req.PaidOn, method, reference, from, note);
        db.CommissionPayouts.Add(payout);
        audit.Record("commission.paid", "CommissionPayout", payout.Id.ToString(), $"{Money.Naira(payout.Amount)} to {realtor.Name}, {method}{(reference is null ? "" : $" {reference}")}");
        return await SaveAsync(ct) is { } error ? error : await OneAsync(payout.Id, ct);
    }

    public async Task<Result<PayoutDto>> VoidPayoutAsync(Guid id, VoidPaymentRequest req, CancellationToken ct)
    {
        if (current.UserId is not { } userId) return Error.Unauthorized();
        if (await db.CommissionPayouts.FirstOrDefaultAsync(p => p.Id == id, ct) is not { } payout) return Error.NotFound("No such payout here.");
        if (payout.VoidedAt is not null) return Error.Conflict("This payout is already cancelled.");
        if (req.Reason.Clean() is not { Length: <= 1000 } reason) return Error.Validation("reason", "Say why it is cancelled, in up to 1,000 characters.");

        var ids = payout.Parts.Select(p => p.AllocationId).ToList();
        foreach (var sale in await db.Allocations.Where(a => ids.Contains(a.Id)).ToListAsync(ct)) sale.Touch();
        payout.Void(userId, reason, clock.GetUtcNow());
        var name = await db.Realtors.Where(r => r.Id == payout.RealtorId).Select(r => r.Name).SingleAsync(ct);
        audit.Record("commission.payout_voided", "CommissionPayout", id.ToString(), $"{Money.Naira(payout.Amount)} to {name}: {reason}");
        return await SaveAsync(ct) is { } error ? error : await OneAsync(id, ct);
    }

    internal static Error WrongRate(string field) => Error.Validation(field, "Give the commission as a percentage from 0 to 100, with up to two decimals.");

    /// <summary>The figures of those of these sales that a realtor brought.</summary>
    internal async Task<IReadOnlyList<Figures>> FiguresAsync(IQueryable<Allocation> sales, CancellationToken ct)
    {
        var rows = await sales.Where(a => a.RealtorId != null).AsNoTracking().Select(a => new
        {
            Allocation = a,
            Received = db.Payments.Where(p => p.AllocationId == a.Id && p.VoidedAt == null).Sum(p => p.Amount),
            PaidOut = db.CommissionPayouts.Where(p => p.VoidedAt == null).SelectMany(p => p.Parts).Where(x => x.AllocationId == a.Id).Sum(x => x.Amount),
        }).ToListAsync(ct);
        return rows.Select(r => new Figures(r.Allocation.Id, r.Allocation.RealtorId!.Value, r.Allocation.Status == AllocationStatus.Cancelled, r.Allocation.Price,
            r.Allocation.Commission!, r.Allocation.CommissionEarned(r.Received), r.PaidOut)).ToList();
    }

    internal async Task<IReadOnlyList<SaleCommissionDto>> OfSalesAsync(IQueryable<Allocation> sales, CancellationToken ct)
    {
        var figures = await FiguresAsync(sales, ct);
        var ids = figures.Select(f => f.RealtorId).Distinct().ToList();
        var names = await db.Realtors.Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Name, ct);
        return figures.Select(f => new SaleCommissionDto(f.AllocationId, f.RealtorId, names[f.RealtorId], f.Terms.Rate, f.Terms.Timing.ToString(),
            f.Cancelled ? 0 : f.Terms.On(f.Price), f.Earned, f.Paid, f.Owed, f.Overpaid)).ToList();
    }

    internal Task<IReadOnlyList<PayoutDto>> PayoutsToAsync(Guid realtorId, CancellationToken ct) =>
        ToDtosAsync(db.CommissionPayouts.Where(p => p.RealtorId == realtorId).OrderByDescending(p => p.PaidOn).ThenByDescending(p => p.CreatedAt), ct);

    private static CommissionTermsDto ToDto(CommissionTerms t) => new(t.Rate, t.Timing.ToString());

    private Task<bool> PaidOutAsync(Guid allocationId, CancellationToken ct) =>
        db.CommissionPayouts.AnyAsync(p => p.VoidedAt == null && p.Parts.Any(x => x.AllocationId == allocationId), ct);

    private static Error AlreadyPaidOut() => Error.Conflict("Commission has already been paid on this sale. Cancel that payout first, then change the realtor.");

    private async Task<Error?> SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict("Someone else changed one of these sales just now. Refresh and try again.");
        }
    }

    private async Task<PayoutDto> OneAsync(Guid id, CancellationToken ct) => (await ToDtosAsync(db.CommissionPayouts.Where(p => p.Id == id), ct))[0];

    private async Task<IReadOnlyList<PayoutDto>> ToDtosAsync(IQueryable<CommissionPayout> query, CancellationToken ct)
    {
        var payouts = await query.AsNoTracking().ToListAsync(ct);
        var saleIds = payouts.SelectMany(p => p.Parts).Select(p => p.AllocationId).Distinct().ToList();
        var about = await db.Allocations.Where(a => saleIds.Contains(a.Id)).Select(a => new
        {
            a.Id,
            Subscriber = db.Subscribers.Where(s => s.Id == a.SubscriberId).Select(s => s.Name).First(),
            Lands = db.LandUnits.Where(l => a.Parcels.Any(p => p.LandUnitId == l.Id)).OrderBy(l => l.Reference).Select(l => l.Reference).ToList(),
        }).ToDictionaryAsync(a => a.Id, ct);
        var staff = payouts.Select(p => p.RecordedByUserId).Concat(payouts.Select(p => p.VoidedByUserId).OfType<Guid>()).Distinct().ToList();
        var names = (await identity.FindManyAsync(staff, ct)).ToDictionary(u => u.Id, u => u.FullName);
        return payouts.Select(p => new PayoutDto(p.Id, p.RealtorId,
            p.Parts.Select(x => new PayoutPartDto(x.AllocationId, about[x.AllocationId].Subscriber, about[x.AllocationId].Lands, x.Amount)).OrderBy(x => x.SubscriberName).ToList(),
            p.Amount, p.PaidOn, p.Method.ToString(), p.Reference, p.PaidFrom, p.Note, p.CreatedAt, names.GetValueOrDefault(p.RecordedByUserId),
            p.VoidedAt, p.VoidedByUserId is { } by ? names.GetValueOrDefault(by) : null, p.VoidReason)).ToList();
    }
}
