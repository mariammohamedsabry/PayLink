using PayLink.Application.Abstractions;
using PayLink.Domain.Notifications;

namespace PayLink.Application.Notifications;

// Delivers pending notifications and schedules retries. A background worker calls ProcessDueAsync every few seconds.
public sealed class NotificationDeliveryService(
    INotificationStore store,
    IEnumerable<INotificationSender> senders,
    NotificationOptions options,
    TimeProvider? clock = null)
{
    private const int BatchSize = 50;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly List<INotificationSender> _senders = senders.ToList();

    // Returns how many notifications were attempted in this pass.
    public async Task<int> ProcessDueAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var due = await store.GetDueAsync(now, BatchSize, cancellationToken);

        foreach (var notification in due)
        {
            var sender = _senders.FirstOrDefault(s => s.Channel == notification.Channel);
            try
            {
                if (sender is null) throw new InvalidOperationException($"No sender is configured for {notification.Channel}.");
                await sender.SendAsync(notification.UserId, notification.Message, cancellationToken);
                notification.MarkSent(now);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                notification.RecordFailure(ex.Message, now, options.RetryDelays);
            }
        }

        await store.SaveChangesAsync(cancellationToken);
        return due.Count;
    }
}

public sealed record NotificationView(
    string Channel, string Message, string Status, int Attempts, string? LastError, string? PaymentReference, DateTime CreatedAt);

public sealed class NotificationQueryService(INotificationStore store)
{
    public async Task<IReadOnlyList<NotificationView>> ListAsync(long userId, CancellationToken cancellationToken = default)
    {
        var list = await store.ListForUserAsync(userId, cancellationToken);
        return list
            .Select(n => new NotificationView(n.Channel.ToString(), n.Message, n.Status.ToString(), n.Attempts, n.LastError, n.PaymentReference, n.CreatedAt))
            .ToArray();
    }
}
