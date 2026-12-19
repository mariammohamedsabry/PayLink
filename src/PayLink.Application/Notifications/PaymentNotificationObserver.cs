using PayLink.Application.Abstractions;
using PayLink.Domain.Notifications;
using PayLink.Domain.Payments;

namespace PayLink.Application.Notifications;

// Observer of payments: a completed or failed payment sends an SMS and a push message (FR-22).
// It only stores the messages; delivery and retries happen later in NotificationDeliveryService,
// so a broken SMS provider can never stop or slow down a payment (hard case 5).
public sealed class PaymentNotificationObserver(INotificationStore store, TimeProvider? clock = null) : IPaymentObserver
{
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Sms, NotificationChannel.Push];
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task OnPaymentChangedAsync(Payment payment, CancellationToken cancellationToken)
    {
        var message = payment.Status switch
        {
            PaymentStatus.Completed => NotificationTemplates.PaymentCompleted(payment),
            PaymentStatus.Refunded => NotificationTemplates.PaymentFailed(payment),
            _ => null
        };
        if (message is null) return;

        var now = _clock.GetUtcNow().UtcDateTime;
        foreach (var channel in Channels)
            await store.AddAsync(new Notification(payment.CustomerUserId, channel, message, payment.Reference, now), cancellationToken);

        await store.SaveChangesAsync(cancellationToken);
    }
}
