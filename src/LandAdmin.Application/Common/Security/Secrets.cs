using System.Security.Cryptography;
using System.Text;

namespace LandAdmin.Application.Common.Security;

internal static class Secrets
{
    /// <summary>SHA-256 as lowercase hex. Refresh tokens and SMS codes are stored only this way.</summary>
    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static bool HashesEqual(string hexA, string hexB) =>
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hexA), Convert.FromHexString(hexB));

    /// <summary>A random URL-safe token of 48 bytes.</summary>
    public static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static string NewSixDigitCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
}
