using PayLink.Application.Abstractions;
using PayLink.Domain.Messaging;
using PayLink.Domain.Payments;

namespace PayLink.Application.Messaging;

// Observer of payments (same role as before, new job): a payment that completed or was refunded is written to the outbox.
// The relay sends it to the broker later, so a broken broker can never stop or slow down a payment (hard case 5).
public sealed class PaymentEventObserver(IOutboxStore outbox, TimeProvider? clock = null) : IPaymentObserver
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task OnPaymentChangedAsync(Payment payment, CancellationToken cancellationToken)
    {
        var routingKey = payment.Status switch
        {
            PaymentStatus.Completed => EventRoutingKeys.PaymentCompleted,
            PaymentStatus.Refunded => EventRoutingKeys.PaymentRefunded,
            _ => null
        };
        if (routingKey is null) return;

        var now = _clock.GetUtcNow().UtcDateTime;
        var message = new PaymentOutcomeEvent(
            payment.Reference, payment.CustomerUserId, payment.Status.ToString(), payment.BillerCode,
            payment.BillAmount, payment.FeeAmount, now);

        await outbox.AddAsync(new OutboxMessage(routingKey, EventJson.Serialize(message), now), cancellationToken);
        await outbox.SaveChangesAsync(cancellationToken);
    }
}
