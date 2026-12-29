namespace LandAdmin.Application.Common.Interfaces;

/// <summary>Sends SMS. A Termii or Africa's Talking implementation replaces the logging one in production.</summary>
public interface ISmsSender
{
    /// <summary>False when messages only go to the log, so the app never says it sent one that nobody got.</summary>
    bool IsConnected => true;

    Task SendAsync(string phoneNumber, string message, CancellationToken ct);
}
