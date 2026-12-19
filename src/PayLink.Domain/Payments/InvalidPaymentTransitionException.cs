namespace PayLink.Domain.Payments;

public sealed class InvalidPaymentTransitionException : InvalidOperationException
{
    public InvalidPaymentTransitionException(PaymentStatus from, PaymentStatus to)
        : base($"A payment cannot move from {from} to {to}.")
    {
        From = from;
        To = to;
    }

    public PaymentStatus From { get; }
    public PaymentStatus To { get; }
}
