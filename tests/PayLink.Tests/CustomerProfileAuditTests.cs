using PayLink.Application.Abstractions;
using PayLink.Application.Fraud;
using PayLink.Application.Accounts;
using PayLink.Domain.Accounts;
using PayLink.Domain.Audit;

namespace PayLink.Tests;

// FR-25: administrative actions on a customer are written to the audit log with who and why.
public class CustomerProfileAuditTests
{
    [Fact]
    public async Task Block_WritesWhoAndWhy()
    {
        var profile = new CustomerProfile(42);
        var audit = new FakeAuditLog();
        var service = new CustomerProfileService(new FakeProfileRepository(profile), audit, new FraudOptions());

        await service.BlockAsync(42, "support:7", "Suspicious velocity");

        Assert.Equal(AccountStatus.Blocked, profile.Status);
        var record = Assert.Single(audit.Records);
        Assert.Equal("support:7", record.Actor);
        Assert.Equal("AccountBlocked", record.Action);
        Assert.Equal("Suspicious velocity", record.Reason);
        Assert.Equal("Customer", record.ReferenceType);
        Assert.Equal("42", record.ReferenceId);
    }

    [Fact]
    public async Task Unblock_WritesWhoAndWhy()
    {
        var profile = new CustomerProfile(42);
        profile.Block();
        var audit = new FakeAuditLog();

        await new CustomerProfileService(new FakeProfileRepository(profile), audit, new FraudOptions()).UnblockAsync(42, "support:7", "Customer verified by phone");

        Assert.Equal(AccountStatus.Active, profile.Status);
        var record = Assert.Single(audit.Records);
        Assert.Equal("AccountUnblocked", record.Action);
        Assert.Equal("Customer verified by phone", record.Reason);
    }

    [Fact]
    public async Task Upgrade_WritesWhoAndWhy()
    {
        var profile = new CustomerProfile(42);
        var audit = new FakeAuditLog();

        await new CustomerProfileService(new FakeProfileRepository(profile), audit, new FraudOptions()).UpgradeToVerifiedAsync(42, "support:7", "ID checked at the branch");

        Assert.Equal(VerificationLevel.Verified, profile.VerificationLevel);
        var record = Assert.Single(audit.Records);
        Assert.Equal("VerificationUpgraded", record.Action);
        Assert.Equal("support:7", record.Actor);
    }

    [Fact]
    public async Task ActionWithoutAReason_IsRefusedAndNothingChanges()
    {
        var profile = new CustomerProfile(42);
        var repository = new FakeProfileRepository(profile);
        var audit = new FakeAuditLog();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            new CustomerProfileService(repository, audit, new FraudOptions()).BlockAsync(42, "support:7", "  "));

        Assert.Equal(AccountStatus.Active, profile.Status);
        Assert.Equal(0, repository.Saves);
        Assert.Empty(audit.Records);
    }

    [Fact]
    public async Task UnknownCustomer_WritesNoAuditRecord()
    {
        var audit = new FakeAuditLog();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            new CustomerProfileService(new FakeProfileRepository(), audit, new FraudOptions()).BlockAsync(99, "support:7", "Suspicious velocity"));

        Assert.Empty(audit.Records);
    }
}

internal sealed class FakeAuditLog : IAuditLog
{
    public List<AuditRecord> Records { get; } = [];

    public Task RecordAsync(AuditRecord record, CancellationToken cancellationToken)
    {
        Records.Add(record);
        return Task.CompletedTask;
    }
}
