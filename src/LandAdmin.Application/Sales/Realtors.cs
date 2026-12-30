using System.Net.Mail;
using LandAdmin.Application.Audit;
using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Contracts;
using LandAdmin.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Sales;

/// <summary>The people who bring buyers to the company.</summary>
public sealed class Realtors(IApplicationDbContext db, Allocations allocations, Commissions commissions, AuditLog audit)
{
    public async Task<IReadOnlyList<RealtorDto>> ListAsync(string? search, int? skip, int? take, CancellationToken ct)
    {
        IQueryable<Realtor> found = db.Realtors;
        if (search.Clean() is { } text)
        {
            var phone = PhoneNumbers.Normalize(text) ?? text;
            found = found.Where(r => r.Name.Contains(text) || r.Phone.Contains(phone) || r.Email == text);
        }
        return await ToDtosAsync(found.OrderByDescending(r => r.IsActive).ThenBy(r => r.Name).ThenBy(r => r.Id).Page(skip, take), ct);
    }

    public async Task<Result<RealtorDetailDto>> GetAsync(Guid id, CancellationToken ct)
    {
        if ((await ToDtosAsync(db.Realtors.Where(r => r.Id == id), ct)).SingleOrDefault() is not { } realtor) return NoRealtor();
        var sales = db.Allocations.Where(a => a.RealtorId == id);
        var commission = (await commissions.OfSalesAsync(sales, ct)).ToDictionary(c => c.AllocationId);
        return new RealtorDetailDto(realtor,
            (await allocations.ToDtosAsync(sales.OrderByDescending(a => a.AgreedOn).ThenByDescending(a => a.CreatedAt), ct)).Select(a => new RealtorSaleDto(a, commission[a.Id])).ToList(),
            await commissions.PayoutsToAsync(id, ct));
    }

    public async Task<Result<RealtorDto>> AddAsync(SaveRealtorRequest req, CancellationToken ct)
    {
        if (await CheckAsync(req, null, ct) is var checkedReq && checkedReq.Error is { } wrong) return wrong;
        var realtor = new Realtor(checkedReq.Value!);
        db.Realtors.Add(realtor);
        audit.Record("realtor.added", "Realtor", realtor.Id.ToString(), realtor.Name);
        await db.SaveChangesAsync(ct);
        return (await ToDtosAsync(db.Realtors.Where(r => r.Id == realtor.Id), ct))[0];
    }

    public async Task<Result<RealtorDto>> UpdateAsync(Guid id, SaveRealtorRequest req, CancellationToken ct)
    {
        var realtor = await db.Realtors.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (realtor is null) return NoRealtor();
        if (await CheckAsync(req, id, ct) is var checkedReq && checkedReq.Error is { } wrong) return wrong;
        var (name, bank, number, rate, active) = (realtor.Name, realtor.Bank, realtor.AccountNumber, realtor.Rate, realtor.IsActive);
        realtor.Change(checkedReq.Value!);
        // The account commission is paid into and the rate are where money could be led astray, so the log names those changes.
        var what = new List<string> { name == realtor.Name ? name : $"{name}, now {realtor.Name}" };
        if ((bank, number) != (realtor.Bank, realtor.AccountNumber)) what.Add($"bank account from {Account(bank, number)} to {Account(realtor.Bank, realtor.AccountNumber)}");
        if (rate != realtor.Rate) what.Add($"commission from {Percent(rate)} to {Percent(realtor.Rate)}");
        if (active != realtor.IsActive) what.Add(realtor.IsActive ? "works with us again" : "no longer works with us");
        audit.Record("realtor.changed", "Realtor", id.ToString(), string.Join("; ", what));
        await db.SaveChangesAsync(ct);
        return (await ToDtosAsync(db.Realtors.Where(r => r.Id == id), ct))[0];
    }

    internal static Error NoRealtor() => Error.NotFound("No such realtor here.");

    private static string Account(string? bank, string? number) => bank is null && number is null ? "none" : $"{bank} {number}".Trim();
    private static string Percent(decimal? rate) => rate is { } r ? $"{r:0.##}%" : "the usual rate";

    private async Task<Result<RealtorDetails>> CheckAsync(SaveRealtorRequest req, Guid? id, CancellationToken ct)
    {
        if (req.Name.Clean() is not { Length: <= 200 } name) return Error.Validation("name", "Give the realtor's name in up to 200 characters.");
        if (PhoneNumbers.Normalize(req.Phone) is not { } phone) return Error.Validation("phone", "Give a phone number that works.");
        var (email, bank, number, account) = (req.Email.Clean(), req.Bank.Clean(), req.AccountNumber.Clean()?.Replace(" ", ""), req.AccountName.Clean());
        if (email is not null && (email.Length > 254 || !MailAddress.TryCreate(email, out _))) return Error.Validation("email", "That email address is not right.");
        if (bank?.Length > 120) return Error.Validation("bank", "The bank can be up to 120 characters.");
        if (number is not null && (number.Length > 30 || !number.All(char.IsAsciiDigit))) return Error.Validation("accountNumber", "An account number has digits only.");
        if (account?.Length > 200) return Error.Validation("accountName", "The account name can be up to 200 characters.");
        if (req.Rate is { } rate && !CommissionTerms.IsRate(rate)) return Commissions.WrongRate("rate");
        // Agencies share phones, so only the same name with the same phone is a repeat.
        if (await db.Realtors.AnyAsync(r => r.Phone == phone && r.Name == name && r.Id != id, ct)) return Error.Conflict($"{name} is already a realtor here with this phone number.");
        return new RealtorDetails(name, phone, email, bank, number, account, req.Rate, req.IsActive);
    }

    private async Task<IReadOnlyList<RealtorDto>> ToDtosAsync(IQueryable<Realtor> query, CancellationToken ct)
    {
        var people = await query.AsNoTracking().ToListAsync(ct);
        var ids = people.Select(r => (Guid?)r.Id).ToList();
        var figures = (await commissions.FiguresAsync(db.Allocations.Where(a => ids.Contains(a.RealtorId)), ct)).ToLookup(f => f.RealtorId);
        return people.Select(r =>
        {
            var mine = figures[r.Id].ToList();
            var sales = mine.Where(f => !f.Cancelled).ToList();
            return new RealtorDto(r.Id, r.Name, r.Phone, r.Email, r.Bank, r.AccountNumber, r.AccountName, r.Rate, r.IsActive, r.CreatedAt,
                sales.Count, sales.Sum(f => f.Price), mine.Sum(f => f.Earned), mine.Sum(f => f.Paid), mine.Sum(f => f.Owed), mine.Sum(f => f.Overpaid));
        }).ToList();
    }
}
