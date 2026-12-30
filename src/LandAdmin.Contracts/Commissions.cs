namespace LandAdmin.Contracts;

/// <summary>The company's usual commission. Changing it leaves sales already made as they were agreed.</summary>
/// <param name="Rate">Percent of the price.</param>
/// <param name="Timing">AsPaid earns a share of each payment; WhenPaidUp earns it all once the land is fully paid for.</param>
public sealed record CommissionTermsDto(decimal Rate, string Timing);

/// <param name="Rate">Their own commission in percent. The company's usual one if left out.</param>
/// <param name="IsActive">False for someone who has stopped. They can't be given new sales.</param>
public sealed record SaveRealtorRequest(
    string Name, string Phone, string? Email = null, string? Bank = null, string? AccountNumber = null, string? AccountName = null, decimal? Rate = null, bool IsActive = true);

/// <summary>Someone who brings buyers, with what they earned over all their sales.</summary>
/// <param name="Rate">Their own rate, or empty for the company's usual one.</param>
/// <param name="Sales">Leaves out cancelled ones, as does SalesPrice.</param>
/// <param name="Overpaid">Paid beyond what was earned, for example on a sale that was cancelled later. It is never taken off Owed.</param>
public sealed record RealtorDto(
    Guid Id, string Name, string Phone, string? Email, string? Bank, string? AccountNumber, string? AccountName, decimal? Rate, bool IsActive, DateTimeOffset AddedAt,
    int Sales, decimal SalesPrice, decimal Earned, decimal Paid, decimal Owed, decimal Overpaid);

/// <summary>The commission on one sale, in naira.</summary>
/// <param name="Total">On the whole price. Nothing when the sale was cancelled.</param>
/// <param name="Earned">So far, from what the subscriber has paid.</param>
/// <param name="Paid">To the realtor, for this sale.</param>
/// <param name="Owed">Earned and not paid yet.</param>
public sealed record SaleCommissionDto(
    Guid AllocationId, Guid RealtorId, string RealtorName, decimal Rate, string Timing, decimal Total, decimal Earned, decimal Paid, decimal Owed, decimal Overpaid);
public sealed record RealtorSaleDto(AllocationDto Allocation, SaleCommissionDto Commission);
public sealed record RealtorDetailDto(RealtorDto Realtor, IReadOnlyList<RealtorSaleDto> Sales, IReadOnlyList<PayoutDto> Payouts);

/// <summary>What all realtors together have earned, been paid and are owed.</summary>
public sealed record CommissionSummaryDto(int Realtors, decimal Earned, decimal Paid, decimal Owed, decimal Overpaid);

/// <summary>Names who brought the buyer of land already reserved or allotted, or changes the rate agreed.</summary>
public sealed record NameRealtorRequest(Guid RealtorId, decimal? Rate = null);

public sealed record PayoutPartRequest(Guid AllocationId, decimal Amount);

/// <summary>Records commission already paid to a realtor. No money is sent.</summary>
/// <param name="Id">Made by the sender. Sending the same id again returns the stored payout instead of a copy.</param>
/// <param name="Parts">How much of it is for each sale.</param>
/// <param name="Method">BankTransfer, BankDeposit, Cheque, Pos, Cash or Other.</param>
/// <param name="AllowMoreThanOwed">Accept more than what is owed on a sale, such as an advance.</param>
public sealed record RecordPayoutRequest(
    Guid Id, IReadOnlyList<PayoutPartRequest> Parts, DateOnly PaidOn, string Method, string? Reference, string? PaidFrom = null, string? Note = null,
    bool AllowRepeatedReference = false, bool AllowMoreThanOwed = false);

public sealed record PayoutPartDto(Guid AllocationId, string SubscriberName, IReadOnlyList<string> LandReferences, decimal Amount);
public sealed record PayoutDto(
    Guid Id, Guid RealtorId, IReadOnlyList<PayoutPartDto> Parts, decimal Amount, DateOnly PaidOn, string Method, string? Reference, string? PaidFrom, string? Note,
    DateTimeOffset RecordedAt, string? RecordedByName, DateTimeOffset? VoidedAt, string? VoidedByName, string? VoidReason);
