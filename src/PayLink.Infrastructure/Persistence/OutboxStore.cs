using Microsoft.EntityFrameworkCore;
using PayLink.Application.Abstractions;
using PayLink.Domain.Messaging;

namespace PayLink.Infrastructure.Persistence;

public sealed class OutboxStore(PayLinkDbContext dbContext) : IOutboxStore
{
    public Task AddAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        dbContext.OutboxMessages.Add(message);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<OutboxMessage>> GetUnpublishedAsync(int maxCount, CancellationToken cancellationToken) =>
        await dbContext.OutboxMessages
            .Where(m => m.PublishedAt == null)
            .OrderBy(m => m.OutboxMessageId)
            .Take(maxCount)
            .ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
