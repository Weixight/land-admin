namespace LandAdmin.Contracts;

/// <param name="Kind">Individual or Organisation.</param>
/// <param name="ContactPerson">Who to speak to at an organisation.</param>
/// <param name="FileNumber">The estate's own number for this subscriber, if it uses one.</param>
public sealed record SaveSubscriberRequest(
    string Kind, string Name, string Phone, string? Email = null, string? Address = null, string? ContactPerson = null,
    string? NextOfKinName = null, string? NextOfKinPhone = null, string? FileNumber = null);

/// <summary>Someone who buys land from the estate, with the totals of the allocations they hold.</summary>
public sealed record SubscriberDto(
    Guid Id, string Kind, string Name, string Phone, string? Email, string? Address, string? ContactPerson,
    string? NextOfKinName, string? NextOfKinPhone, string? FileNumber, DateTimeOffset AddedAt,
    int ParcelCount, double SquareMetres, decimal Price, decimal Paid, decimal Balance, decimal Overdue);

public sealed record SubscriberDetailDto(SubscriberDto Subscriber, IReadOnlyList<AllocationDto> Allocations);

public sealed record ParcelPriceDto(Guid LandId, decimal Price);

/// <summary>Reserves one or more pieces of land for a subscriber. Prices are in naira.</summary>
/// <param name="AgreedOn">Today if left out.</param>
/// <param name="Months">How many monthly payments follow the first one. With none, the whole price is due on the agreed day.</param>
/// <param name="FirstPayment">Due on the agreed day, when the rest is paid monthly.</param>
/// <param name="RealtorId">Who brought the buyer, if a realtor did.</param>
/// <param name="CommissionRate">Percent agreed for this sale. The realtor's own rate, or the company's, if left out.</param>
public sealed record CreateAllocationRequest(
    Guid SubscriberId, IReadOnlyList<ParcelPriceDto> Parcels, DateOnly? AgreedOn = null, string? FileNumber = null, int Months = 0, decimal? FirstPayment = null,
    Guid? RealtorId = null, decimal? CommissionRate = null);

/// <param name="DespiteBalance">Allot the land although it is not fully paid for.</param>
public sealed record ConfirmAllocationRequest(bool DespiteBalance = false, string? Remarks = null);
public sealed record CancelAllocationRequest(string Reason);

/// <param name="Reference">The land's own reference.</param>
/// <param name="EstateReference">The whole land it is in.</param>
/// <param name="Label">Its short name on the map, such as A12.</param>
/// <param name="SquareMetres">As surveyed, or from its paper plan, or else as promised.</param>
public sealed record AllocatedParcelDto(
    Guid LandId, string Reference, string Name, string? Block, string? Use, string EstateReference, LandSizeDto? Size, double SquareMetres, decimal Price,
    string Label, Guid EstateId, string EstateName);

/// <param name="Status">Reserved, Allotted or Cancelled.</param>
/// <param name="Balance">What is still owed. Below zero when more was paid than the price.</param>
/// <param name="Standing">Paying, Overdue or Paid.</param>
/// <param name="Overdue">What should have been paid before today but wasn't.</param>
public sealed record AllocationDto(
    Guid Id, string? FileNumber, string Status, Guid SubscriberId, string SubscriberName, string SubscriberPhone,
    IReadOnlyList<AllocatedParcelDto> Parcels, decimal Price, decimal Paid, decimal Balance,
    DateOnly AgreedOn, DateTimeOffset? AllottedAt, DateTimeOffset? CancelledAt, string? Remarks,
    decimal FirstPayment, int Months, decimal MonthlyPayment, string Standing, decimal Overdue, DateOnly? NextDueOn, decimal? NextDueAmount);

/// <param name="Commission">Empty when no realtor brought the buyer. It is for staff only, so it is not part of AllocationDto, which subscribers get too.</param>
public sealed record AllocationDetailDto(AllocationDto Allocation, IReadOnlyList<PaymentDto> Payments, SaleCommissionDto? Commission);

/// <summary>Who handed over the money. Often not the subscriber.</summary>
/// <param name="Relationship">To the subscriber, such as "Self", "Spouse" or "Employer".</param>
/// <param name="Bank">The bank it was paid from.</param>
public sealed record PayerDto(string Name, string? Phone = null, string? Email = null, string? Relationship = null, string? Bank = null, string? AccountName = null);

/// <summary>Records money already received. Nothing is collected online.</summary>
/// <param name="Id">Made by the sender. Sending the same id again returns the stored payment instead of a copy.</param>
/// <param name="Amount">In naira.</param>
/// <param name="Method">BankTransfer, BankDeposit, Cheque, Pos, Cash or Other.</param>
/// <param name="Reference">The transfer, teller, cheque or POS number. Needed unless the method is Cash or Other.</param>
/// <param name="ReceivedInto">The estate's account it was paid into.</param>
/// <param name="EvidenceFileId">A scan or photo of the teller or receipt, uploaded first.</param>
/// <param name="AllowRepeatedReference">Accept a reference that is already on another payment, such as one transfer for two allocations.</param>
/// <param name="AllowOverpayment">Accept more than the balance.</param>
public sealed record RecordPaymentRequest(
    Guid Id, decimal Amount, DateOnly PaidOn, string Method, string? Reference, PayerDto Payer, string? ReceivedInto = null, string? Note = null,
    Guid? EvidenceFileId = null, bool AllowRepeatedReference = false, bool AllowOverpayment = false);

public sealed record VoidPaymentRequest(string Reason);

public sealed record PaymentDto(
    Guid Id, Guid AllocationId, Guid SubscriberId, string SubscriberName, IReadOnlyList<string> LandReferences, decimal Amount, DateOnly PaidOn, string Method, string? Reference, PayerDto Payer,
    string? ReceivedInto, string? Note, bool HasEvidence, DateTimeOffset RecordedAt, string? RecordedByName,
    DateTimeOffset? VoidedAt, string? VoidedByName, string? VoidReason);

/// <summary>Where the estate's sales stand. Money covers reserved and allotted land, in naira.</summary>
/// <param name="MostOverdue">The allocations that owe the most late money.</param>
public sealed record SalesSummaryDto(
    int Subscribers, int AvailableParcels, int ReservedParcels, int AllottedParcels, int KeptParcels,
    double AvailableSquareMetres, decimal Price, decimal Paid, decimal Balance, decimal Overdue, IReadOnlyList<AllocationDto> MostOverdue);

/// <summary>What a subscriber sees of their own land in one estate.</summary>
public sealed record MyLandDto(string SubscriberName, IReadOnlyList<MyAllocationDto> Allocations);
public sealed record MyAllocationDto(AllocationDto Allocation, IReadOnlyList<MyPaymentDto> Payments, EstateMapDto Map);
public sealed record MyPaymentDto(DateOnly PaidOn, decimal Amount, string Method, string? Reference);
