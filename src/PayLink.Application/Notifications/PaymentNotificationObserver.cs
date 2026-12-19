using PayLink.Application.Abstractions;
using PayLink.Domain.Payments;

namespace PayLink.Application.Notifications;

// Skeleton: the observer does nothing yet (tests first).
public sealed class PaymentNotificationObserver(INotificationStore store, TimeProvider? clock = null) : IPaymentObserver
{
    public Task OnPaymentChangedAsync(Payment payment, CancellationToken cancellationToken) => throw new NotImplementedException();
}
