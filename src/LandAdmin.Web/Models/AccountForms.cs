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

public class RegisterForm
{
    [Required(ErrorMessage = "Enter your full name."), Display(Name = "Full name"), MinLength(3, ErrorMessage = "Enter your full name.")]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = "Enter your email."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Enter your phone number."), Display(Name = "Phone number"), Phone]
    public string PhoneNumber { get; set; } = "";

    [Required(ErrorMessage = "Choose a password."), DataType(DataType.Password),
     MinLength(8, ErrorMessage = "Use at least 8 characters, with a capital letter, a small letter and a number.")]
    public string Password { get; set; } = "";
}

/// <summary>The first page of a new installation: the company, and the account of the person who will run it.</summary>
public sealed class SetupForm : RegisterForm
{
    [Required(ErrorMessage = "Enter the company's name."), MaxLength(200)]
    public string CompanyName { get; set; } = "";

    [MaxLength(200)]
    public string? LegalName { get; set; }

    public string? Code { get; set; }
}

public sealed class CompanyForm
{
    [Required(ErrorMessage = "Enter the company's name."), MaxLength(200)]
    public string Name { get; set; } = "";

    [MaxLength(200)]
    public string? LegalName { get; set; }
}

public sealed class VerifyPhoneForm
{
    [Required(ErrorMessage = "Enter the 6-digit code."), RegularExpression("^[0-9]{6}$", ErrorMessage = "The code is 6 digits.")]
    public string Code { get; set; } = "";
}

public sealed record ActivityViewModel(WorkspaceDto Workspace, IReadOnlyList<AuditEntryDto> Entries);
public sealed record PlotSizesViewModel(WorkspaceDto Workspace, IReadOnlyList<PlotSizeDto> Sizes);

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
    public string Role { get; set; } = RoleNames.EstateManager;
}

public sealed class PlotSizeForm
{
    public string? Name { get; set; }
    public double? WidthFeet { get; set; }
    public double? DepthFeet { get; set; }
    public double? SquareMetres { get; set; }

    public SavePlotSizeRequest ToRequest() => new(Name, WidthFeet, DepthFeet, SquareMetres);
}
