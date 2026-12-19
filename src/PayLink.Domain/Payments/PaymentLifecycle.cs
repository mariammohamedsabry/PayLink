namespace PayLink.Domain.Payments;

// Section 2.5 of the brief as data: the only transitions a payment may make.
public static class PaymentLifecycle
{
    private static readonly Dictionary<PaymentStatus, PaymentStatus[]> Allowed = new()
    {
        [PaymentStatus.Initiated] = [PaymentStatus.FundsHeld, PaymentStatus.Rejected],
        [PaymentStatus.FundsHeld] = [PaymentStatus.SentToBiller],
        [PaymentStatus.SentToBiller] = [PaymentStatus.Completed, PaymentStatus.Failed, PaymentStatus.Unknown],
        [PaymentStatus.Unknown] = [PaymentStatus.Completed, PaymentStatus.Failed],
        [PaymentStatus.Failed] = [PaymentStatus.Refunded],
        [PaymentStatus.Completed] = [],
        [PaymentStatus.Rejected] = [],
        [PaymentStatus.Refunded] = []
    };

    public static bool CanTransition(PaymentStatus from, PaymentStatus to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    public static bool IsFinal(PaymentStatus status) =>
        status is PaymentStatus.Completed or PaymentStatus.Rejected or PaymentStatus.Refunded;
}
