namespace PayLink.Domain.Messaging;

// One event waiting to be sent to the message broker. It is written to the database first and sent afterwards,
// so a broker that is down never loses an event and never stops a payment (outbox pattern).
public class OutboxMessage
{
    private OutboxMessage() { } // For Entity Framework Core.

    public OutboxMessage(string routingKey, string payload, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(routingKey)) throw new ArgumentException("A routing key is required.", nameof(routingKey));
        if (string.IsNullOrWhiteSpace(payload)) throw new ArgumentException("A payload is required.", nameof(payload));

        RoutingKey = routingKey.Trim();
        Payload = payload;
        CreatedAt = nowUtc;
    }

    public long OutboxMessageId { get; private set; }
    public string RoutingKey { get; private set; } = null!;
    public string Payload { get; private set; } = null!;
    public DateTime CreatedAt { get; private set; }
    public DateTime? PublishedAt { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    public void MarkPublished(DateTime nowUtc)
    {
        Attempts++;
        PublishedAt = nowUtc;
        LastError = null;
    }

    public void RecordFailure(string error)
    {
        Attempts++;
        LastError = error.Length > 255 ? error[..255] : error;
    }
}
