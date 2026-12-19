using PayLink.Application.Abstractions;
using PayLink.Application.Fraud;
using PayLink.Domain.Accounts;

namespace PayLink.Tests;

public class FraudRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    private static FraudChain Chain(FakeFraudDataSource data) =>
        new(data, new FraudOptions(), new FixedTimeProvider(new DateTimeOffset(Now)));

    [Fact]
    public async Task ActiveAccountUnderTheLimits_IsAllowed()
    {
        var decision = await Chain(new FakeFraudDataSource()).CheckAsync(1, 350m, default);

        Assert.True(decision.Allowed);
    }

    [Fact]
    public async Task AccountWithoutAProfile_IsAllowed()
    {
        var decision = await Chain(new FakeFraudDataSource { Profile = null }).CheckAsync(1, 350m, default);

        Assert.True(decision.Allowed);
    }

    // ---------- blocked account (FR-21) ----------

    [Fact]
    public async Task AccountBlockedBySupport_IsDenied()
    {
        var data = new FakeFraudDataSource { Profile = new CustomerRiskProfile(AccountStatus.Blocked, null, 5000m) };

        var decision = await Chain(data).CheckAsync(1, 350m, default);

        Assert.False(decision.Allowed);
        Assert.Contains("blocked", decision.Reason);
    }

    [Fact]
    public async Task TemporaryBlockStillRunning_IsDeniedWithTheEndTime()
    {
        var data = new FakeFraudDataSource { Profile = new CustomerRiskProfile(AccountStatus.Blocked, Now.AddMinutes(5), 5000m) };

        var decision = await Chain(data).CheckAsync(1, 350m, default);

        Assert.False(decision.Allowed);
        Assert.Contains("until 2026-12-19 12:05", decision.Reason);
    }

    [Fact]
    public async Task TemporaryBlockThatHasEnded_IsAllowed()
    {
        var data = new FakeFraudDataSource { Profile = new CustomerRiskProfile(AccountStatus.Blocked, Now.AddMinutes(-1), 5000m) };

        var decision = await Chain(data).CheckAsync(1, 350m, default);

        Assert.True(decision.Allowed);
    }

    // ---------- daily limit ----------

    [Fact]
    public async Task PaymentThatWouldPassTheDailyLimit_IsDeniedWithTheNumbers()
    {
        var data = new FakeFraudDataSource { CommittedToday = 4800m };

        var decision = await Chain(data).CheckAsync(1, 300m, default);

        Assert.False(decision.Allowed);
        Assert.Contains("daily limit of 5000.00", decision.Reason);
        Assert.Contains("Paid today: 4800.00", decision.Reason);
    }

    [Fact]
    public async Task PaymentThatReachesTheDailyLimitExactly_IsAllowed()
    {
        var decision = await Chain(new FakeFraudDataSource { CommittedToday = 4800m }).CheckAsync(1, 200m, default);

        Assert.True(decision.Allowed);
    }

    [Fact]
    public async Task VerifiedAccount_HasTheHigherDailyLimit()
    {
        var data = new FakeFraudDataSource
        {
            Profile = new CustomerRiskProfile(AccountStatus.Active, null, 30000m),
            CommittedToday = 20000m
        };

        var decision = await Chain(data).CheckAsync(1, 9000m, default);

        Assert.True(decision.Allowed);
    }

    // ---------- velocity ----------

    [Fact]
    public async Task FivePaymentsInTheWindow_AreStillAllowed()
    {
        var data = new FakeFraudDataSource { RecentCount = 5 };

        var decision = await Chain(data).CheckAsync(1, 100m, default);

        Assert.True(decision.Allowed);
        Assert.Empty(data.Blocks);
    }

    [Fact]
    public async Task SixthPaymentInTheWindow_IsDeniedAndBlocksTheAccountForTenMinutes()
    {
        var data = new FakeFraudDataSource { RecentCount = 6 };

        var decision = await Chain(data).CheckAsync(7, 100m, default);

        Assert.False(decision.Allowed);
        Assert.Contains("More than 5 payments in 60 seconds", decision.Reason);
        Assert.Equal(1, data.Blocks.Count);
        Assert.Equal(7L, data.Blocks[0].UserId);
        Assert.Equal(Now.AddMinutes(10), data.Blocks[0].Until);
    }

    // ---------- chain order ----------

    [Fact]
    public async Task BlockedAccount_StopsTheChainBeforeTheLaterRulesRun()
    {
        var data = new FakeFraudDataSource
        {
            Profile = new CustomerRiskProfile(AccountStatus.Blocked, null, 5000m),
            RecentCount = 6
        };

        var decision = await Chain(data).CheckAsync(1, 100m, default);

        Assert.False(decision.Allowed);
        Assert.Equal(0, data.CountCalls);
        Assert.Empty(data.Blocks);
    }

    [Fact]
    public async Task DailyLimit_StopsTheChainBeforeVelocityRuns()
    {
        var data = new FakeFraudDataSource { CommittedToday = 5000m, RecentCount = 6 };

        var decision = await Chain(data).CheckAsync(1, 100m, default);

        Assert.Contains("daily limit", decision.Reason);
        Assert.Equal(0, data.CountCalls);
    }
}
