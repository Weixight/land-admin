using System.Text.RegularExpressions;

namespace LandAdmin.Application.Common;

public static partial class PhoneNumbers
{
    /// <summary>
    /// Normalises a phone number to E.164. Nigerian local numbers (080..., 070..., 090...) become +234...
    /// Returns null when the input is not a plausible phone number.
    /// </summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var digits = NonDigits().Replace(input, "");
        var plus = input.TrimStart().StartsWith('+');

        if (!plus && digits.Length == 11 && digits.StartsWith('0'))
            digits = "234" + digits[1..];

        return digits.Length is >= 10 and <= 15 ? "+" + digits : null;
    }

    [GeneratedRegex("[^0-9]")]
    private static partial Regex NonDigits();
}
