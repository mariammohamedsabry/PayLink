using PayLink.Domain.Payments;

namespace PayLink.Application.Notifications;

// Message templates for the messages customers receive.
public static class NotificationTemplates
{
    public static string PaymentCompleted(Payment payment) =>
        $"PayLink: your payment of {payment.BillAmount:0.00} EGP to {payment.BillerCode} was completed. " +
        $"Total charged {payment.TotalAmount:0.00} EGP. Reference {payment.Reference}.";

    public static string PaymentFailed(Payment payment) =>
        $"PayLink: your payment of {payment.BillAmount:0.00} EGP to {payment.BillerCode} failed: " +
        $"{payment.FailureReason ?? "the biller refused it"}. Your money was returned to your wallet. Reference {payment.Reference}.";
}
