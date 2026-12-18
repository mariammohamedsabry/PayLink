using PayLink.Domain.Payments;

namespace PayLink.Tests;

public class PaymentLifecycleTests
{
    [Theory]
    [InlineData(PaymentStatus.Initiated, PaymentStatus.FundsHeld)]
    [InlineData(PaymentStatus.Initiated, PaymentStatus.Rejected)]
    [InlineData(PaymentStatus.FundsHeld, PaymentStatus.SentToBiller)]
    [InlineData(PaymentStatus.SentToBiller, PaymentStatus.Completed)]
    [InlineData(PaymentStatus.SentToBiller, PaymentStatus.Failed)]
    [InlineData(PaymentStatus.SentToBiller, PaymentStatus.Unknown)]
    [InlineData(PaymentStatus.Unknown, PaymentStatus.Completed)]
    [InlineData(PaymentStatus.Unknown, PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Failed, PaymentStatus.Refunded)]
    public void AllowedTransitions_AreAccepted(PaymentStatus from, PaymentStatus to) =>
        Assert.True(PaymentLifecycle.CanTransition(from, to));

    [Theory]
    [InlineData(PaymentStatus.Unknown, PaymentStatus.Refunded)]
    [InlineData(PaymentStatus.Initiated, PaymentStatus.SentToBiller)]
    [InlineData(PaymentStatus.FundsHeld, PaymentStatus.Completed)]
    [InlineData(PaymentStatus.Completed, PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Completed, PaymentStatus.Refunded)]
    [InlineData(PaymentStatus.Rejected, PaymentStatus.FundsHeld)]
    [InlineData(PaymentStatus.Failed, PaymentStatus.Completed)]
    [InlineData(PaymentStatus.Refunded, PaymentStatus.Completed)]
    public void ForbiddenTransitions_AreRefused(PaymentStatus from, PaymentStatus to) =>
        Assert.False(PaymentLifecycle.CanTransition(from, to));

    [Fact]
    public void FinalStates_AreCompletedRejectedAndRefunded()
    {
        Assert.True(PaymentLifecycle.IsFinal(PaymentStatus.Completed));
        Assert.True(PaymentLifecycle.IsFinal(PaymentStatus.Rejected));
        Assert.True(PaymentLifecycle.IsFinal(PaymentStatus.Refunded));
        Assert.False(PaymentLifecycle.IsFinal(PaymentStatus.Unknown));
        Assert.False(PaymentLifecycle.IsFinal(PaymentStatus.Failed));
    }

    [Fact]
    public void Payment_FollowsTheHappyPathAndKeepsHistory()
    {
        var payment = Payment.Create(1, 1, "ELECTROCO", "ELECTRICITY", "key-1", 350m, 2.50m);

        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        payment.Complete();

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Equal(352.50m, payment.TotalAmount);
        Assert.Equal(4, payment.History.Count);
    }

    [Fact]
    public void UnknownPayment_CannotBeRefundedDirectly()
    {
        var payment = Payment.Create(1, 1, "ELECTROCO", "ELECTRICITY", "key-2", 100m, 2.50m);
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        payment.MarkUnknown();

        Assert.Throws<InvalidPaymentTransitionException>(() => payment.Refund());
        Assert.Equal(PaymentStatus.Unknown, payment.Status);
    }

    [Fact]
    public void Create_RejectsMoreThanTwoDecimalPlaces() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Payment.Create(1, 1, "ELECTROCO", "ELECTRICITY", "key-3", 10.123m, 2.50m));
}
