using PayLink.Application.Accounts;
using PayLink.Application.Fraud;
using PayLink.Domain.Accounts;

namespace PayLink.Tests;

public class CustomerProfileServiceTests
{
    private const string Actor = "support:7";
    private const string Reason = "Checked by support";

    [Fact]
    public async Task Block_StopsTheAccountUntilSomeoneUnblocksIt()
    {
        var profile = new CustomerProfile(1);
        var repository = new FakeProfileRepository(profile);

        var result = await new CustomerProfileService(repository, new FakeAuditLog(), new FraudOptions()).BlockAsync(1, Actor, Reason);

        Assert.Equal(AccountStatus.Blocked, result.Status);
        Assert.True(profile.BlockedUntil is null);
        Assert.Equal(1, repository.Saves);
    }

    [Fact]
    public async Task Unblock_ReactivatesTheAccountAndClearsATemporaryBlock()
    {
        var profile = new CustomerProfile(1);
        profile.Block(DateTime.UtcNow.AddMinutes(10));
        var repository = new FakeProfileRepository(profile);

        var result = await new CustomerProfileService(repository, new FakeAuditLog(), new FraudOptions()).UnblockAsync(1, Actor, Reason);

        Assert.Equal(AccountStatus.Active, result.Status);
        Assert.True(profile.BlockedUntil is null);
    }

    [Fact]
    public async Task UnknownCustomer_IsNotFound() =>
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            new CustomerProfileService(new FakeProfileRepository(), new FakeAuditLog(), new FraudOptions()).BlockAsync(99, Actor, Reason));

    [Fact]
    public async Task Upgrade_RaisesTheDailyLimit()
    {
        var profile = new CustomerProfile(1);

        var result = await new CustomerProfileService(new FakeProfileRepository(profile), new FakeAuditLog(), new FraudOptions())
            .UpgradeToVerifiedAsync(1, Actor, Reason);

        Assert.Equal(VerificationLevel.Verified, result.VerificationLevel);
        Assert.Equal(30000m, result.DailyPaymentLimit);
    }

    [Fact]
    public async Task Upgrade_ReportsTheLimitInForceNow_NotAFixedNumber()
    {
        var profile = new CustomerProfile(1);
        var options = new FraudOptions { DailyLimitVerified = 50000m };

        var result = await new CustomerProfileService(new FakeProfileRepository(profile), new FakeAuditLog(), options)
            .UpgradeToVerifiedAsync(1, Actor, Reason);

        Assert.Equal(50000m, result.DailyPaymentLimit);
    }
}
