using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Infrastructure.Identity;

/// <summary>Implements the Application's account port with ASP.NET Core Identity.</summary>
internal sealed class IdentityService(UserManager<AppUser> users) : IIdentityService
{
    public async Task<UserAccount?> FindByIdAsync(Guid userId, CancellationToken ct) =>
        ToAccount(await users.Users.FirstOrDefaultAsync(u => u.Id == userId, ct));

    public async Task<UserAccount?> FindByEmailAsync(string email, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(email) ? null : ToAccount(await users.FindByEmailAsync(email.Trim()));

    public async Task<IReadOnlyList<UserAccount>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        if (userIds.Count == 0) return [];
        var found = await users.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToListAsync(ct);
        return found.Select(u => ToAccount(u)!).ToList();
    }

    public Task<bool> PhoneNumberInUseAsync(string phoneNumber, CancellationToken ct) =>
        users.Users.AnyAsync(u => u.PhoneNumber == phoneNumber, ct);

    public async Task<Result<UserAccount>> CreateAsync(string fullName, string email, string phoneNumber, string password, CancellationToken ct, Action<Guid>? savedWithIt = null)
    {
        var user = new AppUser { FullName = fullName, Email = email, UserName = email, PhoneNumber = phoneNumber };
        savedWithIt?.Invoke(user.Id); // UserManager saves the same context, so both are saved or neither is
        var created = await users.CreateAsync(user, password);
        if (created.Succeeded) return ToAccount(user)!;

        if (created.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
            return Error.Conflict("An account with this email already exists.");
        return Error.Validation(created.Errors
            .GroupBy(e => e.Code.Contains("Password") ? "password" : "account")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
    }

    public async Task<PasswordCheck> CheckPasswordAsync(Guid userId, string password, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return PasswordCheck.WrongPassword;
        if (await users.IsLockedOutAsync(user)) return PasswordCheck.LockedOut;

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            return PasswordCheck.WrongPassword;
        }

        await users.ResetAccessFailedCountAsync(user);
        return PasswordCheck.Ok;
    }

    public async Task ConfirmPhoneNumberAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new InvalidOperationException("No such user.");
        user.PhoneNumberConfirmed = true;
        await users.UpdateAsync(user);
    }

    private static UserAccount? ToAccount(AppUser? u) => u is null
        ? null
        : new UserAccount(u.Id, u.FullName, u.Email ?? "", u.PhoneNumber, u.PhoneNumberConfirmed, u.KycStatus, u.LockoutEnd);
}
