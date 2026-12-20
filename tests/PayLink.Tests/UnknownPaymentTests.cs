using PayLink.Application.Fees;
using PayLink.Application.Payments;
using PayLink.Domain.Fees;
using PayLink.Domain.Payments;

namespace PayLink.Tests;

// FR-13: a payment that timed out is asked about again after 1, 5 and 15 minutes.
public class UnknownPaymentTests
{
    private static readonly TimeSpan[] Offsets = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)];

    private static Payment UnknownPayment()
    {
        var payment = Payment.Create(1, 10, "ELECTROCO", "ELECTRICITY", "u1", 100m, 2.50m);
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        payment.MarkUnknown();
        return payment;
    }

    private static DateTime UnknownSince(Payment payment) => payment.History.Last(h => h.To == PaymentStatus.Unknown).ChangedAt;

    // ---------- the schedule on the payment ----------

    [Fact]
    public void FirstCheck_IsPlannedOneMinuteAfterTheTimeout()
    {
        var payment = UnknownPayment();

        payment.PlanStatusCheck(Offsets);

        Assert.Equal(UnknownSince(payment) + TimeSpan.FromMinutes(1), payment.NextStatusCheckAt);
    }

    [Fact]
    public void EachCheckThatFindsNothing_PlansTheNextOne_ThenStops()
    {
        var payment = UnknownPayment();
        payment.PlanStatusCheck(Offsets);

        payment.RecordStatusCheck(Offsets);
        Assert.Equal(UnknownSince(payment) + TimeSpan.FromMinutes(5), payment.NextStatusCheckAt);

        payment.RecordStatusCheck(Offsets);
        Assert.Equal(UnknownSince(payment) + TimeSpan.FromMinutes(15), payment.NextStatusCheckAt);

        payment.RecordStatusCheck(Offsets);
        Assert.True(payment.NextStatusCheckAt is null);
        Assert.Equal(3, payment.StatusChecks);
    }

    [Fact]
    public void ACompletedPayment_HasNoMoreChecks()
    {
        var payment = UnknownPayment();
        payment.PlanStatusCheck(Offsets);

        payment.Complete();

        Assert.True(payment.NextStatusCheckAt is null);
    }

    [Fact]
    public void OnlyAnUnknownPayment_IsChecked()
    {
        var payment = Payment.Create(1, 10, "ELECTROCO", "ELECTRICITY", "u2", 100m, 2.50m);

        Assert.Throws<InvalidOperationException>(() => payment.PlanStatusCheck(Offsets));
    }

    // ---------- the retry service ----------

    private sealed class Rig
    {
        public InMemoryPaymentRepository Payments { get; } = new();
        public InMemoryPaymentLedger Ledger { get; } = new();
        public MutableTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);
        public ScriptedBillerGateway Electro { get; }
        public PaymentService Service { get; }
        public UnknownPaymentRetryService Retry { get; }

        public Rig()
        {
            // The biller never answers within the timeout, so every payment becomes Unknown.
            Electro = new ScriptedBillerGateway("ELECTROCO", async (_, ct) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
                return new BillerPaymentResponse(BillerOutcome.Confirmed);
            });
            Ledger.CreateWallet(1, 10, 1000m);

            var options = new PaymentOptions { BillerTimeout = TimeSpan.FromMilliseconds(100) };
            var fees = new FeeCalculator(new Dictionary<string, IFeeStrategy> { ["ELECTROCO"] = new FixedFee(2.50m) });
            var factory = new BillerGatewayFactory([Electro]);
            Service = new PaymentService(Payments, Ledger, fees, factory, options, ScriptedFraudCheck.AllowAll);
            Retry = new UnknownPaymentRetryService(Payments, new BillerReportingSources([Electro]), Service, options, Clock);
        }

        public async Task<PaymentResult> PayAsync(string key) => await Service.PayAsync(new PayBillCommand(
            1, "ELECTROCO", "ELECTRICITY", key, 100m, new Dictionary<string, string> { ["meter_number"] = "1234567" }));
    }

    [Fact]
    public async Task PaymentThatTimesOut_GetsItsFirstCheckPlanned()
    {
        var rig = new Rig();

        var result = await rig.PayAsync("r1");

        Assert.Equal(PaymentStatus.Unknown, result.Status);
        Assert.True(rig.Payments.All[0].NextStatusCheckAt is not null);
    }

    [Fact]
    public async Task CheckThatIsNotDueYet_DoesNothing()
    {
        var rig = new Rig();
        await rig.PayAsync("r2");
        rig.Clock.Advance(TimeSpan.FromSeconds(30));

        var checkedCount = await rig.Retry.ProcessDueAsync();

        Assert.Equal(0, checkedCount);
        Assert.Equal(0, rig.Payments.All[0].StatusChecks);
    }

    [Fact]
    public async Task BillerThatKnowsThePayment_CompletesIt()
    {
        var rig = new Rig();
        var result = await rig.PayAsync("r3");
        rig.Electro.Records.Add(new BillerPaymentRecord(result.Reference, 100m, DateTime.UtcNow));
        rig.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));

        await rig.Retry.ProcessDueAsync();

        Assert.Equal(PaymentStatus.Completed, rig.Payments.All[0].Status);
        Assert.Equal(0m, rig.Ledger.Held(10));
        Assert.Equal(897.50m, rig.Ledger.Available(10));
    }

    [Fact]
    public async Task BillerThatDoesNotKnowThePayment_IsAskedThreeTimesThenLeftForReconciliation()
    {
        var rig = new Rig();
        await rig.PayAsync("r4");

        rig.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        var first = await rig.Retry.ProcessDueAsync();
        rig.Clock.Advance(TimeSpan.FromMinutes(4));
        var second = await rig.Retry.ProcessDueAsync();
        rig.Clock.Advance(TimeSpan.FromMinutes(10));
        var third = await rig.Retry.ProcessDueAsync();
        rig.Clock.Advance(TimeSpan.FromHours(1));
        var afterwards = await rig.Retry.ProcessDueAsync();

        var payment = rig.Payments.All[0];
        Assert.Equal(1, first);
        Assert.Equal(1, second);
        Assert.Equal(1, third);
        Assert.Equal(0, afterwards);
        Assert.Equal(3, payment.StatusChecks);
        Assert.Equal(PaymentStatus.Unknown, payment.Status);
        Assert.Equal(102.50m, rig.Ledger.Held(10));   // never refunded automatically
    }

    [Fact]
    public async Task BillerThatDoesNotAnswer_CountsAsACheck()
    {
        var rig = new Rig();
        await rig.PayAsync("r5");
        rig.Electro.ReportingFails = true;
        rig.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));

        await rig.Retry.ProcessDueAsync();

        Assert.Equal(1, rig.Payments.All[0].StatusChecks);
        Assert.Equal(PaymentStatus.Unknown, rig.Payments.All[0].Status);
    }
}
