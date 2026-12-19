using PayLink.Domain.Payments;

namespace PayLink.Application.Abstractions;

// Observer pattern: Payment Processing announces a payment that reached an outcome; observers react
// (today: notifications) without Payment Processing knowing about them.
public interface IPaymentObserver
{
    Task OnPaymentChangedAsync(Payment payment, CancellationToken cancellationToken);
}
