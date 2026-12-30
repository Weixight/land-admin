using LandAdmin.Application.Audit;
using LandAdmin.Application.Auth;
using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Security;
using LandAdmin.Contracts;
using LandAdmin.Domain.Companies;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Companies;

/// <summary>
/// Who may set a new installation up. Until someone does, anyone who can open it could make themselves its administrator,
/// so a live one asks for a code that only the person installing it knows.
/// </summary>
public sealed record SetupOptions(bool CodeRequired, string? Code);

/// <summary>The company this installation belongs to: setting it up once, and its details after that.</summary>
public sealed class CompanyProfile(
    IApplicationDbContext db,
    IIdentityService identity,
    SessionTokens tokens,
    ICurrentUser current,
    AuditLog audit,
    SetupOptions setup)
{
    private static readonly Error AlreadyDone = Error.Conflict("The company is already set up. Sign in instead.");

    public async Task<SetupStateDto> StateAsync(CancellationToken ct)
    {
        var name = await db.Companies.Select(c => c.Name).SingleOrDefaultAsync(ct);
        return new SetupStateDto(name is not null, name is null && setup.CodeRequired, name);
    }

    /// <summary>Names the company, creates its first administrator and signs them in. All of it is saved, or none of it.</summary>
    public async Task<Result<AuthResponse>> SetUpAsync(SetUpRequest req, CancellationToken ct)
    {
        if (await db.Companies.AnyAsync(ct)) return AlreadyDone;
        if (setup.CodeRequired)
        {
            if (string.IsNullOrWhiteSpace(setup.Code))
                return Error.Conflict("No setup code has been chosen for this installation. Put one in the API's Setup:Code setting, restart it, and enter it here.");
            if (!Secrets.HashesEqual(Secrets.Hash(setup.Code.Trim()), Secrets.Hash(req.Code?.Trim() ?? "")))
                return Error.Validation("code", "That setup code is not right.");
        }

        var (phoneNumber, errors) = AccountDetails.Check(req.FullName, req.Email, req.PhoneNumber);
        Company? company = null;
        try { company = new Company(req.CompanyName ?? "", req.LegalName); }
        catch (ArgumentException e) { errors["companyName"] = [e.Message]; }
        if (errors.Count > 0) return Error.Validation(errors);
        if (await identity.PhoneNumberInUseAsync(phoneNumber!, ct)) return Error.Conflict("An account with this phone number already exists.");

        try
        {
            var created = await identity.CreateAsync(req.FullName.Trim(), req.Email.Trim(), phoneNumber!, req.Password ?? "", ct, savedWithIt: userId =>
            {
                db.Companies.Add(company!);
                db.CompanyMemberships.Add(new CompanyMembership(userId, CompanyRole.Administrator, grantedByUserId: null));
                audit.RecordFor(userId, "company.set_up", "Company", company!.Id.ToString(), company.Name);
            });
            return created.Value is { } user ? await tokens.IssueAsync(user, ct) : created.Error!;
        }
        catch (DbUpdateException)
        {
            // Someone else finished setting it up in the meantime: the database takes one company only.
            if (await db.Companies.AsNoTracking().AnyAsync(ct)) return AlreadyDone;
            throw;
        }
    }

    /// <summary>The company and the caller's roles in it. A subscriber holds none.</summary>
    public async Task<Result<WorkspaceDto>> WorkspaceAsync(CancellationToken ct) =>
        await db.Companies.AsNoTracking().SingleOrDefaultAsync(ct) is { } company
            ? new WorkspaceDto(company.ToDto(), current.Roles.Select(r => r.ToString()).Order().ToList())
            : Error.Unauthorized(); // an old sign-in to a database that has been replaced

    public async Task<Result<CompanyDto>> RenameAsync(SaveCompanyRequest req, CancellationToken ct)
    {
        var company = await db.Companies.SingleAsync(ct);
        try { company.Rename(req.Name ?? "", req.LegalName); }
        catch (ArgumentException e) { return Error.Validation("name", e.Message); }

        audit.Record("company.renamed", "Company", company.Id.ToString(), company.Name == company.LegalName ? company.Name : $"{company.Name} ({company.LegalName})");
        await db.SaveChangesAsync(ct);
        return company.ToDto();
    }
}
