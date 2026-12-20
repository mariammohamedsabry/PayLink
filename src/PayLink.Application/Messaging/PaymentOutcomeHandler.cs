using PayLink.Application.Abstractions;
using PayLink.Application.Notifications;

namespace PayLink.Application.Messaging;

// Consumer side of the notification flow: a payment outcome arrives from the broker and the customer's messages are queued.
// Delivery and retries stay in NotificationDeliveryService. A broker may deliver the same event twice, so a payment that
// already has its messages is ignored.
public sealed class PaymentOutcomeHandler(
    IPaymentRepository payments,
    INotificationStore notifications,
    PaymentNotificationObserver observer)
{
    public async Task HandleAsync(string payload, CancellationToken cancellationToken = default)
    {
        var message = EventJson.Deserialize<PaymentOutcomeEvent>(payload);

        var payment = await payments.GetByReferenceAsync(message.Reference, cancellationToken)
            ?? throw new KeyNotFoundException($"Payment '{message.Reference}' was not found.");

        var existing = await notifications.ListForUserAsync(payment.CustomerUserId, cancellationToken);
        if (existing.Any(n => n.PaymentReference == payment.Reference)) return;

        await observer.OnPaymentChangedAsync(payment, cancellationToken);
    }
}
