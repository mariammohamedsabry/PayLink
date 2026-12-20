using System.Globalization;
using PayLink.Application.Abstractions;
using PayLink.Domain.Accounts;
using PayLink.Domain.Audit;

namespace PayLink.Application.Accounts;

public sealed record CustomerProfileResult(
    long UserId,
    VerificationLevel VerificationLevel,
    AccountStatus Status,
    decimal DailyPaymentLimit);

public sealed class CustomerProfileService(ICustomerProfileRepository repository)
{
    private readonly IAuditLog? _audit;

    public CustomerProfileService(ICustomerProfileRepository repository, IAuditLog audit) : this(repository) => _audit = audit;

    // FR-2: a verified customer gets the higher daily limit.
    public async Task<CustomerProfileResult> UpgradeToVerifiedAsync(long userId, CancellationToken cancellationToken = default)
    {
        var profile = await repository.GetAsync(userId, cancellationToken)
            ?? throw new KeyNotFoundException("The customer was not found.");

        profile.UpgradeToVerified();
        await repository.SaveChangesAsync(cancellationToken);

        return new CustomerProfileResult(profile.UserId, profile.VerificationLevel, profile.Status, profile.DailyPaymentLimit);
    }

    // FR-21: support blocks an account until someone unblocks it.
    public async Task<CustomerProfileResult> BlockAsync(long userId, CancellationToken cancellationToken = default)
    {
        var profile = await repository.GetAsync(userId, cancellationToken)
            ?? throw new KeyNotFoundException("The customer was not found.");

        profile.Block();
        await repository.SaveChangesAsync(cancellationToken);
        return new CustomerProfileResult(profile.UserId, profile.VerificationLevel, profile.Status, profile.DailyPaymentLimit);
    }

    public async Task<CustomerProfileResult> UnblockAsync(long userId, CancellationToken cancellationToken = default)
    {
        var profile = await repository.GetAsync(userId, cancellationToken)
            ?? throw new KeyNotFoundException("The customer was not found.");

        profile.Unblock();
        await repository.SaveChangesAsync(cancellationToken);
        return new CustomerProfileResult(profile.UserId, profile.VerificationLevel, profile.Status, profile.DailyPaymentLimit);
    }

    // FR-25: the audited versions. Who did it and why are required, and the audit record is saved with the change.
    public Task<CustomerProfileResult> UpgradeToVerifiedAsync(long userId, string actor, string reason, CancellationToken cancellationToken = default) =>
        ApplyAuditedAsync(userId, actor, reason, "VerificationUpgraded", profile => profile.UpgradeToVerified(), cancellationToken);

    public Task<CustomerProfileResult> BlockAsync(long userId, string actor, string reason, CancellationToken cancellationToken = default) =>
        ApplyAuditedAsync(userId, actor, reason, "AccountBlocked", profile => profile.Block(), cancellationToken);

    public Task<CustomerProfileResult> UnblockAsync(long userId, string actor, string reason, CancellationToken cancellationToken = default) =>
        ApplyAuditedAsync(userId, actor, reason, "AccountUnblocked", profile => profile.Unblock(), cancellationToken);

    private async Task<CustomerProfileResult> ApplyAuditedAsync(
        long userId, string actor, string reason, string action, Action<CustomerProfile> change, CancellationToken cancellationToken)
    {
        var audit = _audit ?? throw new InvalidOperationException("No audit log is configured.");

        var profile = await repository.GetAsync(userId, cancellationToken)
            ?? throw new KeyNotFoundException("The customer was not found.");

        // Built first: a missing who or why stops the action before anything changes.
        var record = AuditRecord.Create(actor, action, reason, "Customer", userId.ToString(CultureInfo.InvariantCulture));

        change(profile);
        await audit.RecordAsync(record, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return new CustomerProfileResult(profile.UserId, profile.VerificationLevel, profile.Status, profile.DailyPaymentLimit);
    }
}
