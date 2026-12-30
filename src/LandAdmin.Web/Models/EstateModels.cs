using LandAdmin.Contracts;

namespace LandAdmin.Web.Models;

public sealed record EstateCard(LandDetailDto Detail, MapData Map);

/// <param name="Summary">Empty for people who don't see sales, like the two after it.</param>
public sealed record OverviewModel(IReadOnlyList<EstateCard> Estates, WorkWaitingDto Work, SalesSummaryDto? Summary, SalesReportDto? Report, IReadOnlyList<PaymentDto> Latest);

/// <param name="Sales">Empty for people who don't see sales.</param>
public sealed record EstatesModel(IReadOnlyList<EstateCard> Estates, IReadOnlyList<EstateSalesDto>? Sales);

/// <param name="State">Reserved, Ready, Allotted or Cancelled, or empty for all.</param>
public sealed record AllocationsModel(string? State, string? Search, int Take, AllocationCountsDto Counts, IReadOnlyList<AllocationDto> List, bool More);
public sealed record ReceiptModel(PaymentDto Payment, AllocationDto Allocation, WorkspaceDto Workspace);
public sealed record ReminderModel(Guid Allocation, ReminderDto Reminder);
public sealed record SurveysModel(IReadOnlyList<SurveyRecordDto> Records, SurveyDto? Open, MapData? Map);
public sealed record DivideModel(EstateCard Card, IReadOnlyList<LandDto> Others);
public sealed record AccountModel(UserProfile User, WorkspaceDto? Workspace);

/// <param name="Unplaced">Pieces with no position, which the map can't show.</param>
public sealed record EstateModel(
    IReadOnlyList<LandDto> Estates, LandDetailDto Detail, MapData Map, IReadOnlyList<LandDto> Unplaced, SalesSummaryDto? Summary, IReadOnlyList<SurveyRecordDto> Records, PlotModel? Selected);

/// <summary>One piece of land in the panel beside the map.</summary>
public sealed record PlotModel(LandDto Land, AllocationDetailDto? Held);

public sealed class LandForm
{
    public string? Name { get; set; }
    public string? Reference { get; set; }
    public double? Size { get; set; }
    public string SizeUnit { get; set; } = "Acre";

    public CreateLandRequest ToRequest() => new(Reference?.Trim() ?? "", Name?.Trim(), Size is { } s ? new LandSizeDto(s, SizeUnit) : null);
}

/// <summary>Everything chosen on the four steps of allotting land, kept when something has to be corrected.</summary>
public sealed class AllotForm
{
    public Guid Estate { get; set; }

    /// <summary>Plots, or Area for an exact size cut from open land.</summary>
    public string By { get; set; } = "Plots";
    public List<Guid> Plots { get; set; } = [];
    public double? Quantity { get; set; }
    public string Unit { get; set; } = "Acre";
    public string? UsedFor { get; set; }

    public Guid? SubscriberId { get; set; }
    public string Kind { get; set; } = "Individual";
    public string? Name { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? KinName { get; set; }
    public string? KinPhone { get; set; }

    public string? Price { get; set; }
    public DateOnly? AgreedOn { get; set; }

    /// <summary>Once or Monthly.</summary>
    public string Pay { get; set; } = "Once";
    public string? FirstPayment { get; set; }
    public int? Months { get; set; }
    public bool AllotNow { get; set; }

    /// <summary>Empty when the company found the buyer itself.</summary>
    public Guid? RealtorId { get; set; }

    /// <summary>Percent. Empty for the realtor's usual one.</summary>
    public string? CommissionRate { get; set; }
    public string? FileNumber { get; set; }
}

public sealed record AllotModel(
    AllotForm Form, int Step, string? Error, IReadOnlyList<LandDto> Estates, LandDetailDto Detail, MapData Map, IReadOnlyList<SubscriberDto> Subscribers, IReadOnlyList<RealtorDto> Realtors, CommissionTermsDto Terms);

/// <param name="Realtors">Those who can be named for this sale. Empty for people who can't name one.</param>
public sealed record AllocationModel(AllocationDetailDto Detail, WorkspaceDto Workspace, MapData Map, bool Fresh, IReadOnlyList<RealtorDto> Realtors);

public sealed record SubscribersModel(string? Search, IReadOnlyList<SubscriberDto> List, bool More, SubscriberDetailDto? Open, AllocationDetailDto? Land, MapData? Map);

public sealed class SubscriberForm
{
    public Guid? Id { get; set; }
    public string Kind { get; set; } = "Individual";
    public string? Name { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? ContactPerson { get; set; }
    public string? KinName { get; set; }
    public string? KinPhone { get; set; }
    public string? FileNumber { get; set; }

    public static SubscriberForm Of(SubscriberDto s) => new()
    {
        Id = s.Id, Kind = s.Kind, Name = s.Name, Phone = s.Phone, Email = s.Email, Address = s.Address, ContactPerson = s.ContactPerson,
        KinName = s.NextOfKinName, KinPhone = s.NextOfKinPhone, FileNumber = s.FileNumber,
    };

    public SaveSubscriberRequest ToRequest() => new(Kind, Name ?? "", Phone ?? "", Email, Address, ContactPerson, KinName, KinPhone, FileNumber);
}

/// <param name="Allocation">What the open payment was for, as it stands now.</param>
public sealed record PaymentsModel(string? Search, string? Method, DateOnly? From, DateOnly? To, int Take, PaymentTotalDto Total, IReadOnlyList<PaymentDto> List, bool More, PaymentDto? Open, AllocationDto? Allocation);

public sealed class PaymentForm
{
    /// <summary>Made when the form is opened, so sending it twice records one payment.</summary>
    public Guid Id { get; set; }
    public Guid? Allocation { get; set; }

    /// <summary>Self, or Other when someone else paid for the subscriber.</summary>
    public string Who { get; set; } = "Self";
    public string? PayerName { get; set; }
    public string? PayerPhone { get; set; }
    public string? Relationship { get; set; }
    public string? Amount { get; set; }
    public DateOnly? PaidOn { get; set; }
    public string Method { get; set; } = "BankTransfer";
    public string? Bank { get; set; }
    public string? Reference { get; set; }
    public string? ReceivedInto { get; set; }
    public string? Note { get; set; }
    public IFormFile? Proof { get; set; }

    /// <summary>A proof already uploaded by an earlier try.</summary>
    public Guid? ProofId { get; set; }
    public string? ProofName { get; set; }
    public bool AllowRepeatedReference { get; set; }
    public bool AllowOverpayment { get; set; }
}

public sealed record RecordPaymentModel(PaymentForm Form, IReadOnlyList<AllocationDto> Allocations, string? Error);

public sealed class ImportPlanForm
{
    /// <summary>Empty when the plan is of land that is not in the app yet.</summary>
    public Guid? Land { get; set; }
    public string? NewName { get; set; }
    public string? NewReference { get; set; }
    public IFormFile? Scan { get; set; }
}

public sealed record ImportPlanModel(ImportPlanForm Form, IReadOnlyList<LandDto> Lands, string? Error);

/// <summary>Sent by digitise.js.</summary>
public sealed record SavePlanRequest(PlanTitleDto Title, DigitizePlanRequest Boundary, bool Adopt);

public sealed class SignForm
{
    public string? SurveyorName { get; set; }
    public string? Licence { get; set; }
    public bool BeaconsConfirmed { get; set; }
    public string? Remarks { get; set; }
}
