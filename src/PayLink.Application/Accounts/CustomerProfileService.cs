using PayLink.Application.Abstractions;
using PayLink.Domain.Accounts;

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

    // TDD red step (FR-25): the audited versions. They exist only so the tests compile; the next step writes them.
    public Task<CustomerProfileResult> UpgradeToVerifiedAsync(long userId, string actor, string reason, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("TDD red step.");

    public Task<CustomerProfileResult> BlockAsync(long userId, string actor, string reason, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("TDD red step.");

    public Task<CustomerProfileResult> UnblockAsync(long userId, string actor, string reason, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("TDD red step.");
}
