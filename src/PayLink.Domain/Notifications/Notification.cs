namespace PayLink.Domain.Notifications;

public enum NotificationChannel { Sms, Push, Email }

public enum NotificationStatus { Pending, Sent, Undelivered }

// One message to one customer on one channel. A failed delivery is retried 3 times, then marked Undelivered (FR-23).
public class Notification
{
    public const int MaxRetries = 3;

    private Notification() { } // For Entity Framework Core.

    public Notification(long userId, NotificationChannel channel, string message, string? paymentReference, DateTime nowUtc)
    {
        if (userId <= 0) throw new ArgumentOutOfRangeException(nameof(userId));
        if (string.IsNullOrWhiteSpace(message)) throw new ArgumentException("A message is required.", nameof(message));

        UserId = userId;
        Channel = channel;
        Message = message.Trim();
        PaymentReference = paymentReference;
        Status = NotificationStatus.Pending;
        Attempts = 0;
        NextAttemptAt = nowUtc;
        CreatedAt = UpdatedAt = nowUtc;
    }

    public long NotificationId { get; private set; }
    public long UserId { get; private set; }
    public string? PaymentReference { get; private set; }
    public NotificationChannel Channel { get; private set; }
    public string Message { get; private set; } = null!;
    public NotificationStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public DateTime? NextAttemptAt { get; private set; }
    public string? LastError { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public void MarkSent(DateTime nowUtc)
    {
        throw new NotImplementedException();
    }

    // The first attempt plus MaxRetries retries; the delay before each retry comes from retryDelays.
    public void RecordFailure(string error, DateTime nowUtc, IReadOnlyList<TimeSpan> retryDelays)
    {
        throw new NotImplementedException();
    }

    private void EnsurePending()
    {
        if (Status != NotificationStatus.Pending)
            throw new InvalidOperationException($"A {Status} notification cannot be delivered again.");
    }
}
