namespace LandAdmin.Contracts;

public sealed record RegisterRequest(string FullName, string Email, string PhoneNumber, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record AuthResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, UserProfile User);
public sealed record UserProfile(Guid Id, string FullName, string Email, string? PhoneNumber, bool PhoneConfirmed, string KycStatus, bool IsPlatformAdmin);
public sealed record VerifyPhoneRequest(string Code);
