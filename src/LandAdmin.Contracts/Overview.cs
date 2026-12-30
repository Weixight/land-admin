namespace LandAdmin.Contracts;

/// <summary>Money received in one month, by the day it was paid. Cancelled payments are left out.</summary>
/// <param name="Month">The first day of the month.</param>
public sealed record MonthReceivedDto(DateOnly Month, int Payments, decimal Amount);
public sealed record MethodReceivedDto(string Method, int Payments, decimal Amount);

/// <summary>One whole land with how its sales stand.</summary>
/// <param name="SquareMetres">Empty when its size is not known yet.</param>
public sealed record EstateSalesDto(
    Guid LandId, string Reference, string Name, double? SquareMetres, int Parcels, int AvailableParcels, double AvailableSquareMetres,
    decimal Price, decimal Paid, decimal Balance, decimal Overdue);

/// <param name="Months">The last twelve, oldest first, ending with this month.</param>
/// <param name="Methods">How people paid over all time, largest first.</param>
/// <param name="Payments">How many payments were recorded over all time, leaving out cancelled ones.</param>
public sealed record SalesReportDto(IReadOnlyList<MonthReceivedDto> Months, IReadOnlyList<MethodReceivedDto> Methods, IReadOnlyList<EstateSalesDto> Estates, int Payments);

/// <summary>An allocation that is behind on its payment plan.</summary>
/// <param name="DaysLate">Since the oldest payment that is not covered yet.</param>
/// <param name="RemindedAt">When a reminder was last sent.</param>
public sealed record OverdueDto(AllocationDto Allocation, int DaysLate, DateTimeOffset? RemindedAt);

/// <summary>The words of a reminder, and whether this server can send them itself.</summary>
/// <param name="CanSend">False until an SMS provider is connected.</param>
public sealed record ReminderDto(string Phone, string Message, bool CanSend, DateTimeOffset? RemindedAt);

/// <summary>How many allocations are in each state. Ready ones are reserved and fully paid for.</summary>
public sealed record AllocationCountsDto(int All, int Reserved, int Ready, int Allotted, int Cancelled);

public sealed record PaymentTotalDto(int Payments, decimal Amount);

/// <summary>What waits for someone at the estate. Sales figures are empty for people who may not see them.</summary>
/// <param name="ReadyToAllot">Reserved land that is fully paid for.</param>
/// <param name="ReadyNames">The first few subscribers it is for.</param>
/// <param name="SurveysToSign">Surveys sent in from the field.</param>
/// <param name="PlansToFinish">Lands with a paper plan but no boundary yet.</param>
public sealed record WorkWaitingDto(
    int ReadyToAllot, IReadOnlyList<string> ReadyNames, int SurveysToSign, IReadOnlyList<string> SurveyLands,
    int Overdue, string? MostOverdueName, decimal MostOverdueAmount, IReadOnlyList<PlanToFinishDto> PlansToFinish);
public sealed record PlanToFinishDto(Guid PlanId, Guid LandId, string LandName);

/// <summary>One thing found by the search box.</summary>
/// <param name="Kind">Estate, Land, Subscriber, Realtor or Payment.</param>
/// <param name="ParentId">For a piece of land, the whole land it is in.</param>
public sealed record SearchHitDto(string Kind, Guid Id, Guid? ParentId, string Title, string Detail, string Note);
