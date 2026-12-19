using Microsoft.Extensions.Logging;
using PayLink.Application.Abstractions;
using PayLink.Domain.Notifications;

namespace PayLink.Infrastructure.Notifications;

// Stands in for the real SMS, push and email providers. Support and the demo can switch a provider "down"
// to see the retry rules work (hard case 5).
public sealed class SimulatedProviders
{
    private volatile bool _smsDown;
    private volatile bool _pushDown;
    private volatile bool _emailDown;

    public bool IsDown(NotificationChannel channel) => channel switch
    {
        NotificationChannel.Sms => _smsDown,
        NotificationChannel.Push => _pushDown,
        _ => _emailDown
    };

    public void SetDown(NotificationChannel channel, bool down)
    {
        switch (channel)
        {
            case NotificationChannel.Sms: _smsDown = down; break;
            case NotificationChannel.Push: _pushDown = down; break;
            default: _emailDown = down; break;
        }
    }
}

public sealed class SimulatedNotificationSender(
    NotificationChannel channel,
    SimulatedProviders providers,
    ILogger<SimulatedNotificationSender> logger) : INotificationSender
{
    public NotificationChannel Channel => channel;

    public Task SendAsync(long userId, string message, CancellationToken cancellationToken)
    {
        if (providers.IsDown(channel))
            throw new InvalidOperationException($"The {channel} provider is not answering.");

        logger.LogInformation("{Channel} to user {UserId}: {Message}", channel, userId, message);
        return Task.CompletedTask;
    }
}
