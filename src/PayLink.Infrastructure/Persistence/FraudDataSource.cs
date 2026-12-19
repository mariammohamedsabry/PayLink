using Microsoft.EntityFrameworkCore;
using PayLink.Application.Abstractions;
using PayLink.Domain.Payments;

namespace PayLink.Infrastructure.Persistence;

public sealed class FraudDataSource(PayLinkDbContext dbContext) : IFraudDataSource
{
    // Payments that hold money or have taken it count against the daily limit; rejected, failed and refunded ones do not.
    private static readonly PaymentStatus[] CommittedStatuses =
        [PaymentStatus.FundsHeld, PaymentStatus.SentToBiller, PaymentStatus.Unknown, PaymentStatus.Completed];

    public async Task<CustomerRiskProfile?> GetRiskProfileAsync(long customerUserId, CancellationToken cancellationToken)
    {
        var profile = await dbContext.CustomerProfiles
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.UserId == customerUserId, cancellationToken);

        return profile is null ? null : new CustomerRiskProfile(profile.Status, profile.BlockedUntil, profile.DailyPaymentLimit);
    }

    public Task<decimal> GetCommittedTotalSinceAsync(long customerUserId, DateTime sinceUtc, CancellationToken cancellationToken) =>
        dbContext.Payments
            .Where(p => p.CustomerUserId == customerUserId && p.CreatedAt >= sinceUtc && CommittedStatuses.Contains(p.Status))
            .SumAsync(p => p.BillAmount, cancellationToken);

    public Task<int> CountPaymentsSinceAsync(long customerUserId, DateTime sinceUtc, CancellationToken cancellationToken) =>
        dbContext.Payments.CountAsync(p => p.CustomerUserId == customerUserId && p.CreatedAt >= sinceUtc, cancellationToken);

    public async Task BlockUntilAsync(long customerUserId, DateTime untilUtc, CancellationToken cancellationToken)
    {
        var profile = await dbContext.CustomerProfiles.SingleOrDefaultAsync(p => p.UserId == customerUserId, cancellationToken);
        if (profile is null) return;

        profile.Block(untilUtc);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
