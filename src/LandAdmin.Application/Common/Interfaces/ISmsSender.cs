namespace LandAdmin.Application.Common.Interfaces;

/// <summary>Sends SMS. A Termii or Africa's Talking implementation replaces the logging one in production.</summary>
public interface ISmsSender
{
    Task SendAsync(string phoneNumber, string message, CancellationToken ct);
}
