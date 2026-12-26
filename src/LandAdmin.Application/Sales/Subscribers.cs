using System.Net.Mail;
using LandAdmin.Application.Audit;
using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Contracts;
using LandAdmin.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Sales;

/// <summary>The people and organisations an estate sells land to.</summary>
public sealed class Subscribers(IApplicationDbContext db, ITenantContext tenant, Allocations allocations, AuditLog audit)
{
    public async Task<IReadOnlyList<SubscriberDto>> ListAsync(string? search, int? skip, int? take, CancellationToken ct)
    {
        IQueryable<Subscriber> found = db.Subscribers;
        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim();
            var phone = PhoneNumbers.Normalize(search) ?? search;
            var land = LandSearch.Matching(db, search);
            found = found.Where(s => s.Name.Contains(search) || s.Phone.Contains(phone) || s.FileNumber == search || s.Email == search
                || db.Allocations.Any(a => a.SubscriberId == s.Id && land.Any(l => l.AllocationId == a.Id)));
        }
        return await ToDtosAsync(found.OrderBy(s => s.Name).ThenBy(s => s.Id).Page(skip, take), ct);
    }

    public async Task<Result<SubscriberDetailDto>> GetAsync(Guid id, CancellationToken ct) =>
        (await ToDtosAsync(db.Subscribers.Where(s => s.Id == id), ct)).SingleOrDefault() is { } subscriber
            ? new SubscriberDetailDto(subscriber, await allocations.OfSubscriberAsync(id, ct))
            : NoSubscriber();

    public async Task<Result<SubscriberDto>> AddAsync(SaveSubscriberRequest req, CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return Error.BadRequest($"This call needs the {TenantHeader.Name} header.");
        if (await CheckAsync(req, null, ct) is var checkedReq && checkedReq.Error is { } wrong) return wrong;
        var subscriber = new Subscriber(tenantId, checkedReq.Value!);
        db.Subscribers.Add(subscriber);
        audit.Record("subscriber.added", "Subscriber", subscriber.Id.ToString(), subscriber.Name);
        await db.SaveChangesAsync(ct);
        return (await ToDtosAsync(db.Subscribers.Where(s => s.Id == subscriber.Id), ct))[0];
    }

    public async Task<Result<SubscriberDto>> UpdateAsync(Guid id, SaveSubscriberRequest req, CancellationToken ct)
    {
        var subscriber = await db.Subscribers.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (subscriber is null) return NoSubscriber();
        if (await CheckAsync(req, id, ct) is var checkedReq && checkedReq.Error is { } wrong) return wrong;
        var before = subscriber.Name;
        subscriber.Change(checkedReq.Value!);
        audit.Record("subscriber.changed", "Subscriber", id.ToString(), before == subscriber.Name ? before : $"{before}, now {subscriber.Name}");
        await db.SaveChangesAsync(ct);
        return (await ToDtosAsync(db.Subscribers.Where(s => s.Id == id), ct))[0];
    }

    internal static Error NoSubscriber() => Error.NotFound("No such subscriber here.");

    private async Task<Result<SubscriberDetails>> CheckAsync(SaveSubscriberRequest req, Guid? id, CancellationToken ct)
    {
        if (!Enum.TryParse<SubscriberKind>(req.Kind, ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
            return Error.Validation("kind", "Choose individual or organisation.");
        if (req.Name.Clean() is not { Length: <= 200 } name) return Error.Validation("name", "Give the subscriber's name in up to 200 characters.");
        if (PhoneNumbers.Normalize(req.Phone) is not { } phone) return Error.Validation("phone", "Give a phone number that works.");
        var email = req.Email.Clean();
        if (email is not null && (email.Length > 254 || !MailAddress.TryCreate(email, out _))) return Error.Validation("email", "That email address is not right.");
        var (address, contact, kin, file) = (req.Address.Clean(), req.ContactPerson.Clean(), req.NextOfKinName.Clean(), req.FileNumber.Clean());
        if (address?.Length > 400) return Error.Validation("address", "The address can be up to 400 characters.");
        if (contact?.Length > 200) return Error.Validation("contactPerson", "The contact person can be up to 200 characters.");
        if (kin?.Length > 200) return Error.Validation("nextOfKinName", "The next of kin can be up to 200 characters.");
        string? kinPhone = null;
        if (req.NextOfKinPhone.Clean() is { } typed && (kinPhone = PhoneNumbers.Normalize(typed)) is null)
            return Error.Validation("nextOfKinPhone", "The next of kin's phone number is not right.");
        if (file?.Length > 60) return Error.Validation("fileNumber", "The file number can be up to 60 characters.");

        if (file is not null && await db.Subscribers.AnyAsync(s => s.FileNumber == file && s.Id != id, ct))
            return Error.Conflict($"File number {file} belongs to another subscriber.");
        // Families and companies share phones, so only the same name with the same phone is a repeat.
        if (await db.Subscribers.AnyAsync(s => s.Phone == phone && s.Name == name && s.Id != id, ct))
            return Error.Conflict($"{name} is already a subscriber here with this phone number.");
        return new SubscriberDetails(kind, name, phone, email, address, contact, kin, kinPhone, file);
    }

    private async Task<IReadOnlyList<SubscriberDto>> ToDtosAsync(IQueryable<Subscriber> query, CancellationToken ct)
    {
        var people = await query.AsNoTracking().ToListAsync(ct);
        var held = (await allocations.HeldByAsync(people.Select(s => s.Id).ToList(), ct)).ToLookup(a => a.SubscriberId);
        return people.Select(s => new SubscriberDto(s.Id, s.Kind.ToString(), s.Name, s.Phone, s.Email, s.Address, s.ContactPerson,
            s.NextOfKinName, s.NextOfKinPhone, s.FileNumber, s.CreatedAt,
            held[s.Id].Sum(a => a.Parcels.Count), held[s.Id].Sum(a => a.Parcels.Sum(p => p.SquareMetres)),
            held[s.Id].Sum(a => a.Price), held[s.Id].Sum(a => a.Paid), held[s.Id].Sum(a => a.Balance), held[s.Id].Sum(a => a.Overdue))).ToList();
    }
}
