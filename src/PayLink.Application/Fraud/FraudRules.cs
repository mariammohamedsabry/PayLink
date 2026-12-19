using PayLink.Application.Abstractions;

namespace PayLink.Application.Fraud;

// Skeleton: the chain exists but no rule is implemented yet (tests first).
public abstract class FraudRule
{
    public FraudRule SetNext(FraudRule next) => throw new NotImplementedException();

    public Task<FraudDecision> CheckAsync(FraudCheckContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    protected abstract Task<FraudDecision> EvaluateAsync(FraudCheckContext context, CancellationToken cancellationToken);
}

public sealed class BlockedAccountRule : FraudRule
{
    protected override Task<FraudDecision> EvaluateAsync(FraudCheckContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}

public sealed class DailyLimitRule(IFraudDataSource data) : FraudRule
{
    protected override Task<FraudDecision> EvaluateAsync(FraudCheckContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}

public sealed class VelocityRule(IFraudDataSource data, FraudOptions options) : FraudRule
{
    protected override Task<FraudDecision> EvaluateAsync(FraudCheckContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}

public sealed class FraudChain(IFraudDataSource data, FraudOptions options, TimeProvider? clock = null) : IFraudCheck
{
    public Task<FraudDecision> CheckAsync(long customerUserId, decimal amount, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
