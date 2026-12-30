using LandAdmin.Contracts;

namespace LandAdmin.Web.Models;

public sealed record RealtorsModel(string? Search, IReadOnlyList<RealtorDto> List, bool More, RealtorDetailDto? Open, CommissionSummaryDto Summary, CommissionTermsDto Terms);

public sealed class RealtorForm
{
    public Guid? Id { get; set; }
    public string? Name { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Bank { get; set; }
    public string? AccountNumber { get; set; }
    public string? AccountName { get; set; }

    /// <summary>Percent. Empty for the company's usual one.</summary>
    public string? Rate { get; set; }
    public bool Stopped { get; set; }

    public static RealtorForm Of(RealtorDto r) => new()
    {
        Id = r.Id, Name = r.Name, Phone = r.Phone, Email = r.Email, Bank = r.Bank, AccountNumber = r.AccountNumber, AccountName = r.AccountName,
        Rate = r.Rate?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), Stopped = !r.IsActive,
    };

    public SaveRealtorRequest ToRequest(decimal? rate) => new(Name ?? "", Phone ?? "", Email, Bank, AccountNumber, AccountName, rate, !Stopped);
}

public sealed record EditRealtorModel(RealtorForm Form, CommissionTermsDto Terms, string? Error);

public sealed class TermsForm
{
    public string? Rate { get; set; }
    public string Timing { get; set; } = "AsPaid";
}

public sealed record TermsModel(TermsForm Form, string? Error);

public sealed class PayoutPartForm
{
    public Guid Sale { get; set; }

    /// <summary>Empty or zero leaves the sale out.</summary>
    public string? Amount { get; set; }
}

public sealed class PayoutForm
{
    /// <summary>Made when the form is opened, so sending it twice records one payout.</summary>
    public Guid Id { get; set; }
    public List<PayoutPartForm> Parts { get; set; } = [];
    public DateOnly? PaidOn { get; set; }
    public string Method { get; set; } = "BankTransfer";
    public string? Reference { get; set; }
    public string? PaidFrom { get; set; }
    public string? Note { get; set; }
    public bool AllowRepeatedReference { get; set; }
    public bool AllowMoreThanOwed { get; set; }
}

public sealed record PayoutModel(PayoutForm Form, RealtorDetailDto Detail, string? Error);
