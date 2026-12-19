using PayLink.Domain.Notifications;

namespace PayLink.Application.Abstractions;

public interface INotificationStore
{
    Task AddAsync(Notification notification, CancellationToken cancellationToken);

    // Pending notifications whose next attempt time has come.
    Task<IReadOnlyList<Notification>> GetDueAsync(DateTime nowUtc, int maxCount, CancellationToken cancellationToken);

    Task<IReadOnlyList<Notification>> ListForUserAsync(long userId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
