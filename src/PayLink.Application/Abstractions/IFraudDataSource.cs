using PayLink.Domain.Accounts;

namespace PayLink.Application.Abstractions;

public sealed record CustomerRiskProfile(AccountStatus Status, DateTime? BlockedUntilUtc, decimal DailyLimit);

// What the fraud rules need to know. The implementation reads the database; tests use a fake.
public interface IFraudDataSource
{
    Task<CustomerRiskProfile?> GetRiskProfileAsync(long customerUserId, CancellationToken cancellationToken);

    // Bill amounts of today's payments that hold or have taken money (not rejected, failed or refunded ones).
    Task<decimal> GetCommittedTotalSinceAsync(long customerUserId, DateTime sinceUtc, CancellationToken cancellationToken);

    // All payment attempts since the given time, including the one being checked.
    Task<int> CountPaymentsSinceAsync(long customerUserId, DateTime sinceUtc, CancellationToken cancellationToken);

    Task BlockUntilAsync(long customerUserId, DateTime untilUtc, CancellationToken cancellationToken);
}
