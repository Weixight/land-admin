namespace LandAdmin.Api.Auth;

/// <summary>Sends SMS. A Termii or Africa's Talking implementation replaces the logging one in production.</summary>
public interface ISmsSender
{
    Task SendAsync(string phoneNumber, string message, CancellationToken ct);
}

internal sealed class LoggingSmsSender(ILogger<LoggingSmsSender> log) : ISmsSender
{
    public Task SendAsync(string phoneNumber, string message, CancellationToken ct)
    {
        log.LogWarning("SMS not sent (no SMS provider configured). To {Phone}: {Message}", phoneNumber, message);
        return Task.CompletedTask;
    }
}
