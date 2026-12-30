using LandAdmin.Domain.Common;

namespace LandAdmin.Domain.Sales;

/// <summary>What the company keeps about a realtor. Only the name and phone are always needed.</summary>
/// <param name="Rate">Their own commission in percent, or null for the company's usual one.</param>
public sealed record RealtorDetails(string Name, string Phone, string? Email, string? Bank, string? AccountNumber, string? AccountName, decimal? Rate, bool IsActive);

/// <summary>Someone outside the company who brings buyers and is paid a commission. They don't need an account in the app.</summary>
public sealed class Realtor : Entity
{
    private Realtor() { }

    public Realtor(RealtorDetails details) => Change(details);

    public string Name { get; private set; } = "";
    public string Phone { get; private set; } = "";
    public string? Email { get; private set; }

    /// <summary>Where their commission is paid.</summary>
    public string? Bank { get; private set; }
    public string? AccountNumber { get; private set; }
    public string? AccountName { get; private set; }

    /// <summary>Only offered for new sales. A sale already made keeps the rate it was made with.</summary>
    public decimal? Rate { get; private set; }

    /// <summary>One who has stopped can't be given new sales, but is still owed for the old ones.</summary>
    public bool IsActive { get; private set; }

    public void Change(RealtorDetails d)
    {
        if (d.Rate is { } rate) CommissionTerms.RequireRate(rate);
        (Name, Phone, Email, Bank, AccountNumber, AccountName, Rate, IsActive) = (d.Name, d.Phone, d.Email, d.Bank, d.AccountNumber, d.AccountName, d.Rate, d.IsActive);
    }
}
