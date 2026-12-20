using PayLink.Domain.Messaging;

namespace PayLink.Application.Abstractions;

public interface IOutboxStore
{
    Task AddAsync(OutboxMessage message, CancellationToken cancellationToken);

    // Oldest first, so events leave in the order they happened.
    Task<IReadOnlyList<OutboxMessage>> GetUnpublishedAsync(int maxCount, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
