using Microsoft.EntityFrameworkCore;
using PayLink.Application.Abstractions;
using PayLink.Domain.Notifications;

namespace PayLink.Infrastructure.Persistence;

public sealed class NotificationStore(PayLinkDbContext dbContext) : INotificationStore
{
    public Task AddAsync(Notification notification, CancellationToken cancellationToken)
    {
        dbContext.Notifications.Add(notification);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<Notification>> GetDueAsync(DateTime nowUtc, int maxCount, CancellationToken cancellationToken) =>
        await dbContext.Notifications
            .Where(n => n.Status == NotificationStatus.Pending && n.NextAttemptAt <= nowUtc)
            .OrderBy(n => n.NextAttemptAt)
            .Take(maxCount)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Notification>> ListForUserAsync(long userId, CancellationToken cancellationToken) =>
        await dbContext.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.NotificationId)
            .ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
