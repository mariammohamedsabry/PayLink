using System.Globalization;
using PayLink.Application.Abstractions;
using PayLink.Application.Fraud;
using PayLink.Domain.Accounts;
using PayLink.Domain.Audit;

namespace PayLink.Application.Accounts;

public sealed record CustomerProfileResult(
    long UserId,
    VerificationLevel VerificationLevel,
    AccountStatus Status,
    decimal DailyPaymentLimit);

// Administrative actions on a customer. Each one needs who did it and why, and writes an audit record (FR-25).
public sealed class CustomerProfileService(ICustomerProfileRepository repository, IAuditLog audit, FraudOptions fraudOptions)
{
    // FR-2: a verified customer gets the higher daily limit.
    public Task<CustomerProfileResult> UpgradeToVerifiedAsync(long userId, string actor, string reason, CancellationToken cancellationToken = default) =>
        ApplyAsync(userId, actor, reason, "VerificationUpgraded", profile => profile.UpgradeToVerified(), cancellationToken);

    // FR-21: support blocks an account until someone unblocks it.
    public Task<CustomerProfileResult> BlockAsync(long userId, string actor, string reason, CancellationToken cancellationToken = default) =>
        ApplyAsync(userId, actor, reason, "AccountBlocked", profile => profile.Block(), cancellationToken);

    public Task<CustomerProfileResult> UnblockAsync(long userId, string actor, string reason, CancellationToken cancellationToken = default) =>
        ApplyAsync(userId, actor, reason, "AccountUnblocked", profile => profile.Unblock(), cancellationToken);

    private async Task<CustomerProfileResult> ApplyAsync(
        long userId, string actor, string reason, string action, Action<CustomerProfile> change, CancellationToken cancellationToken)
    {
        var profile = await repository.GetAsync(userId, cancellationToken)
            ?? throw new KeyNotFoundException("The customer was not found.");

        // Built first: a missing who or why stops the action before anything changes.
        var record = AuditRecord.Create(actor, action, reason, "Customer", userId.ToString(CultureInfo.InvariantCulture));

        change(profile);
        await audit.RecordAsync(record, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return new CustomerProfileResult(profile.UserId, profile.VerificationLevel, profile.Status, fraudOptions.DailyLimitFor(profile.VerificationLevel));
    }
}
