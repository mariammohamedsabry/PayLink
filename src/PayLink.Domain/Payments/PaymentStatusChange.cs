namespace PayLink.Domain.Payments;

// One row of a payment's history (FR-20: support can see the full history).
public class PaymentStatusChange
{
    private PaymentStatusChange() { } // For Entity Framework Core.

    internal PaymentStatusChange(PaymentStatus? from, PaymentStatus to, string? reason)
    {
        From = from;
        To = to;
        Reason = reason;
        ChangedAt = DateTime.UtcNow;
    }

    public long PaymentStatusChangeId { get; private set; }
    public long PaymentId { get; private set; }
    public PaymentStatus? From { get; private set; }
    public PaymentStatus To { get; private set; }
    public string? Reason { get; private set; }
    public DateTime ChangedAt { get; private set; }
}
