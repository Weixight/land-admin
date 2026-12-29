using LandAdmin.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace LandAdmin.Infrastructure.Messaging;

/// <summary>Writes the SMS to the log instead of sending it. For development until an SMS provider is set up.</summary>
internal sealed class LoggingSmsSender(ILogger<LoggingSmsSender> log) : ISmsSender
{
    public bool IsConnected => false;

    public Task SendAsync(string phoneNumber, string message, CancellationToken ct)
    {
        log.LogWarning("SMS not sent (no SMS provider configured). To {Phone}: {Message}", phoneNumber, message);
        return Task.CompletedTask;
    }
}
