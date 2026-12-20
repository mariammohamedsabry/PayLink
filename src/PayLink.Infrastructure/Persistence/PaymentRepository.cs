using Microsoft.EntityFrameworkCore;
using PayLink.Application.Abstractions;
using PayLink.Domain.Payments;

namespace PayLink.Infrastructure.Persistence;

public sealed class PaymentRepository(PayLinkDbContext dbContext) : IPaymentRepository
{
    public async Task<(Payment Payment, bool Created)> AddIfAbsentAsync(Payment payment, CancellationToken cancellationToken)
    {
        var existing = await FindByKeyAsync(payment.CustomerUserId, payment.IdempotencyKey, cancellationToken);
        if (existing is not null) return (existing, false);

        dbContext.Payments.Add(payment);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return (payment, true);
        }
        catch (DbUpdateException)
        {
            // Two identical requests arrived together and the unique index refused the second one.
            foreach (var change in payment.History) dbContext.Entry(change).State = EntityState.Detached;
            dbContext.Entry(payment).State = EntityState.Detached;

            existing = await FindByKeyAsync(payment.CustomerUserId, payment.IdempotencyKey, cancellationToken);
            if (existing is not null) return (existing, false);
            throw;
        }
    }

    public Task<Payment?> GetByReferenceAsync(string reference, CancellationToken cancellationToken) =>
        dbContext.Payments
            .Include(p => p.History)
            .SingleOrDefaultAsync(p => p.Reference == reference, cancellationToken);

    // Statuses of payments that were actually sent to the biller (the others never left PayLink).
    private static readonly PaymentStatus[] SentStatuses =
        [PaymentStatus.SentToBiller, PaymentStatus.Completed, PaymentStatus.Failed, PaymentStatus.Refunded, PaymentStatus.Unknown];

    public async Task<IReadOnlyList<Payment>> GetDueStatusChecksAsync(DateTime nowUtc, int maxCount, CancellationToken cancellationToken) =>
        await dbContext.Payments
            .Include(p => p.History)
            .Where(p => p.Status == PaymentStatus.Unknown && p.NextStatusCheckAt <= nowUtc)
            .OrderBy(p => p.NextStatusCheckAt)
            .Take(maxCount)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> ListSentToBillerAsync(
        string billerCode, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await dbContext.Payments
            .Include(p => p.History)
            .Where(p => p.BillerCode == billerCode && p.CreatedAt >= fromUtc && p.CreatedAt < toUtc && SentStatuses.Contains(p.Status))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> ListByCustomerAsync(long customerUserId, CancellationToken cancellationToken) =>
        await dbContext.Payments
            .AsNoTracking()
            .Where(p => p.CustomerUserId == customerUserId)
            .OrderByDescending(p => p.PaymentId)
            .ToListAsync(cancellationToken);

    public Task SaveAsync(Payment payment, CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);

    private Task<Payment?> FindByKeyAsync(long customerUserId, string idempotencyKey, CancellationToken cancellationToken) =>
        dbContext.Payments
            .Include(p => p.History)
            .SingleOrDefaultAsync(p => p.CustomerUserId == customerUserId && p.IdempotencyKey == idempotencyKey, cancellationToken);
}
