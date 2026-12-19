using PayLink.Application.Accounts;
using PayLink.Domain.Accounts;

namespace PayLink.Tests;

public class CustomerProfileServiceTests
{
    [Fact]
    public async Task Block_StopsTheAccountUntilSomeoneUnblocksIt()
    {
        var profile = new CustomerProfile(1);
        var repository = new FakeProfileRepository(profile);

        var result = await new CustomerProfileService(repository).BlockAsync(1);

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

        var result = await new CustomerProfileService(repository).UnblockAsync(1);

        Assert.Equal(AccountStatus.Active, result.Status);
        Assert.True(profile.BlockedUntil is null);
    }

    [Fact]
    public async Task UnknownCustomer_IsNotFound() =>
        await Assert.ThrowsAsync<KeyNotFoundException>(() => new CustomerProfileService(new FakeProfileRepository()).BlockAsync(99));

    [Fact]
    public async Task Upgrade_RaisesTheDailyLimit()
    {
        var profile = new CustomerProfile(1);

        var result = await new CustomerProfileService(new FakeProfileRepository(profile)).UpgradeToVerifiedAsync(1);

        Assert.Equal(VerificationLevel.Verified, result.VerificationLevel);
        Assert.Equal(30000m, result.DailyPaymentLimit);
    }
}
