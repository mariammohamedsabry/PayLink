using PayLink.Application.Abstractions;
using PayLink.Domain.Accounts;

namespace PayLink.Application.Fraud;

// Chain of Responsibility: each rule either stops the payment or hands it to the next rule.
public abstract class FraudRule
{
    private FraudRule? _next;

    public FraudRule SetNext(FraudRule next)
    {
        _next = next;
        return next;
    }

    public async Task<FraudDecision> CheckAsync(FraudCheckContext context, CancellationToken cancellationToken)
    {
        var decision = await EvaluateAsync(context, cancellationToken);
        if (!decision.Allowed || _next is null) return decision;
        return await _next.CheckAsync(context, cancellationToken);
    }

    protected abstract Task<FraudDecision> EvaluateAsync(FraudCheckContext context, CancellationToken cancellationToken);
}

public sealed class BlockedAccountRule : FraudRule
{
    protected override Task<FraudDecision> EvaluateAsync(FraudCheckContext context, CancellationToken cancellationToken)
    {
        var profile = context.Profile;
        if (profile is null || profile.Status != AccountStatus.Blocked) return Task.FromResult(FraudDecision.Allow);

        // A block with an end time (the velocity rule) lifts itself; a block without one stays until support unblocks.
        if (profile.BlockedUntilUtc is { } until)
        {
            return Task.FromResult(until > context.NowUtc
                ? FraudDecision.Deny($"The account is blocked until {until:yyyy-MM-dd HH:mm} UTC.")
                : FraudDecision.Allow);
        }

        return Task.FromResult(FraudDecision.Deny("The account is blocked. Please contact support."));
    }
}

public sealed class DailyLimitRule(IFraudDataSource data) : FraudRule
{
    protected override async Task<FraudDecision> EvaluateAsync(FraudCheckContext context, CancellationToken cancellationToken)
    {
        if (context.Profile is null) return FraudDecision.Allow;

        var limit = context.Profile.DailyLimit;
        var paidToday = await data.GetCommittedTotalSinceAsync(context.CustomerUserId, context.NowUtc.Date, cancellationToken);

        return paidToday + context.Amount > limit
            ? FraudDecision.Deny($"The daily limit of {limit:0.00} EGP would be exceeded. Paid today: {paidToday:0.00} EGP.")
            : FraudDecision.Allow;
    }
}

public sealed class VelocityRule(IFraudDataSource data, FraudOptions options) : FraudRule
{
    protected override async Task<FraudDecision> EvaluateAsync(FraudCheckContext context, CancellationToken cancellationToken)
    {
        var count = await data.CountPaymentsSinceAsync(context.CustomerUserId, context.NowUtc - options.Window, cancellationToken);
        if (count <= options.MaxPaymentsInWindow) return FraudDecision.Allow;

        await data.BlockUntilAsync(context.CustomerUserId, context.NowUtc + options.BlockDuration, cancellationToken);
        return FraudDecision.Deny(
            $"More than {options.MaxPaymentsInWindow} payments in {options.Window.TotalSeconds:0} seconds. " +
            $"The account is blocked for {options.BlockDuration.TotalMinutes:0} minutes.");
    }
}

// Builds the chain: blocked account, then daily limit, then velocity.
public sealed class FraudChain : IFraudCheck
{
    private readonly IFraudDataSource _data;
    private readonly TimeProvider _clock;
    private readonly FraudRule _head;

    public FraudChain(IFraudDataSource data, FraudOptions options, TimeProvider? clock = null)
    {
        _data = data;
        _clock = clock ?? TimeProvider.System;

        _head = new BlockedAccountRule();
        _head.SetNext(new DailyLimitRule(data)).SetNext(new VelocityRule(data, options));
    }

    public async Task<FraudDecision> CheckAsync(long customerUserId, decimal amount, CancellationToken cancellationToken)
    {
        var profile = await _data.GetRiskProfileAsync(customerUserId, cancellationToken);
        var context = new FraudCheckContext(customerUserId, amount, _clock.GetUtcNow().UtcDateTime, profile);
        return await _head.CheckAsync(context, cancellationToken);
    }
}
