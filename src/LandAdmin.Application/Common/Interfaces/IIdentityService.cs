using LandAdmin.Application.Common.Models;

namespace LandAdmin.Application.Common.Interfaces;

public enum PasswordCheck { Ok, WrongPassword, LockedOut }

/// <summary>Accounts and passwords. Implemented with ASP.NET Core Identity in Infrastructure.</summary>
public interface IIdentityService
{
    Task<UserAccount?> FindByIdAsync(Guid userId, CancellationToken ct);
    Task<UserAccount?> FindByEmailAsync(string email, CancellationToken ct);
    Task<IReadOnlyList<UserAccount>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);
    Task<bool> PhoneNumberInUseAsync(string phoneNumber, CancellationToken ct);

    /// <summary>Creates the account. Fails with a validation or conflict error for a weak password or a taken email.</summary>
    /// <param name="savedWithIt">Gets the new account's id and adds records that must be saved together with it, or not at all.</param>
    Task<Result<UserAccount>> CreateAsync(string fullName, string email, string phoneNumber, string password, CancellationToken ct, Action<Guid>? savedWithIt = null);

    /// <summary>Checks the password, counting failures towards a lockout and clearing them on success.</summary>
    Task<PasswordCheck> CheckPasswordAsync(Guid userId, string password, CancellationToken ct);

    /// <summary>Marks the phone number confirmed. Saved together with any other pending changes.</summary>
    Task ConfirmPhoneNumberAsync(Guid userId, CancellationToken ct);
}
