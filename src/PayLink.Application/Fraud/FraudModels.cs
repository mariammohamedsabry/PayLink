using PayLink.Application.Abstractions;

namespace PayLink.Application.Fraud;

public sealed record FraudDecision(bool Allowed, string? Reason = null)
{
    public static readonly FraudDecision Allow = new(true);
    public static FraudDecision Deny(string reason) => new(false, reason);
}

public sealed record FraudCheckContext(long CustomerUserId, decimal Amount, DateTime NowUtc, CustomerRiskProfile? Profile);

// Section 2.6: more than 5 payments in 60 seconds blocks the account for 10 minutes.
public sealed class FraudOptions
{
    public int MaxPaymentsInWindow { get; init; } = 5;
    public TimeSpan Window { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan BlockDuration { get; init; } = TimeSpan.FromMinutes(10);
}

public interface IFraudCheck
{
    Task<FraudDecision> CheckAsync(long customerUserId, decimal amount, CancellationToken cancellationToken);
}
