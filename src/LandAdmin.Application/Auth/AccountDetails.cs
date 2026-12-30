using LandAdmin.Application.Common;

namespace LandAdmin.Application.Auth;

/// <summary>What every new account needs, whether someone signs up or sets the company up.</summary>
internal static class AccountDetails
{
    public static (string? PhoneNumber, Dictionary<string, string[]> Errors) Check(string? fullName, string? email, string? phone)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length < 3) errors["fullName"] = ["Enter your full name."];
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) errors["email"] = ["Enter a valid email address."];
        var phoneNumber = PhoneNumbers.Normalize(phone);
        if (phoneNumber is null) errors["phoneNumber"] = ["Enter a valid phone number, for example 08031234567 or +2348031234567."];
        return (phoneNumber, errors);
    }
}
