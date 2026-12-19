using PayLink.Domain.Notifications;

namespace PayLink.Application.Abstractions;

// One implementation per channel (SMS, push, email). SendAsync throws when the provider fails.
public interface INotificationSender
{
    NotificationChannel Channel { get; }
    Task SendAsync(long userId, string message, CancellationToken cancellationToken);
}
