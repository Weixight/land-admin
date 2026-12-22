using System.ComponentModel.DataAnnotations;
using LandAdmin.Contracts;

namespace LandAdmin.Web.Models;

public sealed class LoginForm
{
    [Required(ErrorMessage = "Enter your email."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Enter your password."), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public sealed class RegisterForm
{
    [Required(ErrorMessage = "Enter your full name."), Display(Name = "Full name, as on your NIN"), MinLength(3, ErrorMessage = "Enter your full name.")]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = "Enter your email."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Enter your phone number."), Display(Name = "Phone number"), Phone]
    public string PhoneNumber { get; set; } = "";

    [Required(ErrorMessage = "Choose a password."), DataType(DataType.Password),
     MinLength(8, ErrorMessage = "Use at least 8 characters, with a capital letter, a small letter and a number.")]
    public string Password { get; set; } = "";
}

public sealed class VerifyPhoneForm
{
    [Required(ErrorMessage = "Enter the 6-digit code."), RegularExpression("^[0-9]{6}$", ErrorMessage = "The code is 6 digits.")]
    public string Code { get; set; } = "";
}

public sealed class HomeViewModel
{
    public required UserProfile User { get; init; }
    public required IReadOnlyList<WorkspaceDto> Workspaces { get; init; }
    public WorkspaceDto? Current { get; init; }
    public required IReadOnlyList<TenantDto> OtherTenants { get; init; }

    /// <summary>Filled only for an administrator of the current workspace.</summary>
    public int? MemberCount { get; init; }

    /// <summary>Filled only for an administrator or approver of the current workspace.</summary>
    public IReadOnlyList<AuditEntryDto>? RecentActivity { get; init; }
}

public sealed class ActivityViewModel
{
    public required WorkspaceDto Workspace { get; init; }
    public required IReadOnlyList<AuditEntryDto> Entries { get; init; }
}

public sealed class TeamViewModel
{
    public required WorkspaceDto Workspace { get; init; }
    public required IReadOnlyList<MemberDto> Members { get; init; }
    public GrantRoleForm Grant { get; init; } = new();
}

public sealed class GrantRoleForm
{
    [Required(ErrorMessage = "Enter their account email."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    public string Email { get; set; } = "";

    [Required]
    public string Role { get; set; } = RoleNames.SurveyOfficer;
}

public sealed class DirectoryViewModel
{
    public required IReadOnlyList<TenantDto> Tenants { get; init; }
    public required IReadOnlyList<WorkspaceDto> Workspaces { get; init; }
}

public sealed class PlotSizesViewModel
{
    public required WorkspaceDto Workspace { get; init; }
    public required IReadOnlyList<PlotSizeDto> Sizes { get; init; }
}

public sealed class PlotSizeForm
{
    public string? Name { get; set; }
    public double? WidthFeet { get; set; }
    public double? DepthFeet { get; set; }
    public double? SquareMetres { get; set; }

    public SavePlotSizeRequest ToRequest() => new(Name, WidthFeet, DepthFeet, SquareMetres);
}
