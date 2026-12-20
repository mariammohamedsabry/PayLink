using PayLink.Domain.Payments;

namespace PayLink.Application.Abstractions;

public interface IPaymentRepository
{
    // Idempotency: when the same (customer, key) already exists, the stored payment is returned and Created is false.
    // The database enforces this with a unique index so two simultaneous requests cannot both create a payment.
    Task<(Payment Payment, bool Created)> AddIfAbsentAsync(Payment payment, CancellationToken cancellationToken);

    Task<Payment?> GetByReferenceAsync(string reference, CancellationToken cancellationToken);

    Task<IReadOnlyList<Payment>> ListByCustomerAsync(long customerUserId, CancellationToken cancellationToken);

    // Unknown payments whose next status check is due.
    Task<IReadOnlyList<Payment>> GetDueStatusChecksAsync(DateTime nowUtc, int maxCount, CancellationToken cancellationToken);

    // Payments of one biller that were sent to it (or have been resolved since) and were created in the given period.
    Task<IReadOnlyList<Payment>> ListSentToBillerAsync(string billerCode, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    Task SaveAsync(Payment payment, CancellationToken cancellationToken);
}
