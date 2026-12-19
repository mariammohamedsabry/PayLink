using PayLink.Application.Abstractions;

namespace PayLink.Application.Notifications;

// Skeleton: delivery and retries are not implemented yet (tests first).
public sealed class NotificationDeliveryService(
    INotificationStore store,
    IEnumerable<INotificationSender> senders,
    NotificationOptions options,
    TimeProvider? clock = null)
{
    public Task<int> ProcessDueAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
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
