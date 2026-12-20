using PayLink.Application.Fees;
using PayLink.Application.Payments;
using PayLink.Application.Reconciliation;
using PayLink.Domain.Fees;
using PayLink.Domain.Payments;
using PayLink.Domain.Reconciliation;

namespace PayLink.Tests;

// FR-26 and hard case 7: compare PayLink's payments with the biller's settlement file.
public class ReconciliationServiceTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private sealed class Rig
    {
        public InMemoryPaymentRepository Payments { get; } = new();
        public InMemoryPaymentLedger Ledger { get; } = new();
        public InMemoryReconciliationStore Store { get; } = new();
        public ScriptedBillerGateway Electro { get; }
        public PaymentService Service { get; }
        public ReconciliationService Reconciliation { get; }

        public Rig()
        {
            // The meter number tells the fake biller what to do: ok = confirm, refuse = refuse, slow = never answer in time, async = accept.
            Electro = new ScriptedBillerGateway("ELECTROCO", async (request, ct) =>
            {
                switch (request.Inputs["meter_number"])
                {
                    case "refuse": return new BillerPaymentResponse(BillerOutcome.Refused, "E1", "Meter number not found");
                    case "async": return new BillerPaymentResponse(BillerOutcome.Accepted);
                    case "slow":
                        await Task.Delay(TimeSpan.FromSeconds(5), ct);
                        return new BillerPaymentResponse(BillerOutcome.Confirmed);
                    default: return new BillerPaymentResponse(BillerOutcome.Confirmed);
                }
            });
            Ledger.CreateWallet(1, 10, 1000m);

            var options = new PaymentOptions { BillerTimeout = TimeSpan.FromMilliseconds(100) };
            var fees = new FeeCalculator(new Dictionary<string, IFeeStrategy> { ["ELECTROCO"] = new FixedFee(2.50m) });
            Service = new PaymentService(Payments, Ledger, fees, new BillerGatewayFactory([Electro]), options, ScriptedFraudCheck.AllowAll);
            Reconciliation = new ReconciliationService(Payments, new BillerReportingSources([Electro]), Service, Store);
        }

        public async Task<string> PayAsync(string key, string meter, decimal amount = 100m) =>
            (await Service.PayAsync(new PayBillCommand(1, "ELECTROCO", "ELECTRICITY", key, amount,
                new Dictionary<string, string> { ["meter_number"] = meter }))).Reference;

        public void BillerReceived(string reference, decimal amount) =>
            Electro.Records.Add(new BillerPaymentRecord(reference, amount, DateTime.UtcNow));

        public Task<ReconciliationRun> RunAsync() => Reconciliation.RunAsync("ELECTROCO", Today);

        public PaymentStatus StatusOf(string reference) => Payments.All.Single(p => p.Reference == reference).Status;
    }

    [Fact]
    public async Task WhenBothSidesAgree_ThereAreNoDifferences()
    {
        var rig = new Rig();
        var reference = await rig.PayAsync("a", "ok");
        rig.BillerReceived(reference, 100m);

        var run = await rig.RunAsync();

        Assert.Equal(1, run.CheckedCount);
        Assert.Empty(run.Differences);
    }

    // Hard case 7
    [Fact]
    public async Task PaymentThatFailedHereButIsInTheBillersFile_IsFlaggedForSupportAndNotChanged()
    {
        var rig = new Rig();
        var reference = await rig.PayAsync("b", "refuse");
        rig.BillerReceived(reference, 100m);
        var availableBefore = rig.Ledger.Available(10);

        var run = await rig.RunAsync();

        var difference = Assert.Single(run.Differences);
        Assert.Equal(DifferenceKind.FailedHereButPaidAtBiller, difference.Kind);
        Assert.Equal(DifferenceAction.FlaggedForSupport, difference.Action);
        Assert.Equal(ReviewStatus.Open, difference.ReviewStatus);
        Assert.Equal(reference, difference.Reference);
        Assert.Equal(PaymentStatus.Refunded, rig.StatusOf(reference));
        Assert.Equal(availableBefore, rig.Ledger.Available(10));
    }

    [Fact]
    public async Task CompletedPaymentMissingFromTheBillersFile_IsFlagged()
    {
        var rig = new Rig();
        var reference = await rig.PayAsync("c", "ok");

        var run = await rig.RunAsync();

        var difference = Assert.Single(run.Differences);
        Assert.Equal(DifferenceKind.MissingAtBiller, difference.Kind);
        Assert.Equal(PaymentStatus.Completed, rig.StatusOf(reference));
    }

    [Fact]
    public async Task DifferentAmounts_AreFlagged()
    {
        var rig = new Rig();
        var reference = await rig.PayAsync("d", "ok");
        rig.BillerReceived(reference, 90m);

        var run = await rig.RunAsync();

        var difference = Assert.Single(run.Differences);
        Assert.Equal(DifferenceKind.AmountMismatch, difference.Kind);
        Assert.Equal(100m, difference.LocalAmount);
        Assert.Equal(90m, difference.BillerAmount);
    }

    [Fact]
    public async Task UnknownPaymentListedByTheBiller_IsCompleted()
    {
        var rig = new Rig();
        var reference = await rig.PayAsync("e", "slow");
        Assert.Equal(PaymentStatus.Unknown, rig.StatusOf(reference));
        rig.BillerReceived(reference, 100m);

        var run = await rig.RunAsync();

        var difference = Assert.Single(run.Differences);
        Assert.Equal(DifferenceKind.UnknownConfirmedByBiller, difference.Kind);
        Assert.Equal(DifferenceAction.PaymentCompleted, difference.Action);
        Assert.Equal(PaymentStatus.Completed, rig.StatusOf(reference));
        Assert.Equal(0m, rig.Ledger.Held(10));
        Assert.Equal(897.50m, rig.Ledger.Available(10));
    }

    [Fact]
    public async Task UnknownPaymentNotInTheBillersFile_IsFailedAndTheMoneyReturned()
    {
        var rig = new Rig();
        var reference = await rig.PayAsync("f", "slow");

        var run = await rig.RunAsync();

        var difference = Assert.Single(run.Differences);
        Assert.Equal(DifferenceKind.UnknownNotFoundAtBiller, difference.Kind);
        Assert.Equal(DifferenceAction.PaymentFailedAndRefunded, difference.Action);
        Assert.Equal(PaymentStatus.Refunded, rig.StatusOf(reference));
        Assert.Equal(1000m, rig.Ledger.Available(10));
        Assert.Equal(0m, rig.Ledger.Held(10));
    }

    [Fact]
    public async Task PaymentStillWaitingForACallback_IsLeftAloneWhenTheFileDoesNotListIt()
    {
        var rig = new Rig();
        var reference = await rig.PayAsync("g", "async");

        var run = await rig.RunAsync();

        Assert.Empty(run.Differences);
        Assert.Equal(PaymentStatus.SentToBiller, rig.StatusOf(reference));
    }

    [Fact]
    public async Task PaymentStillWaitingForACallback_IsCompletedWhenTheFileListsIt()
    {
        var rig = new Rig();
        var reference = await rig.PayAsync("h", "async");
        rig.BillerReceived(reference, 100m);

        await rig.RunAsync();

        Assert.Equal(PaymentStatus.Completed, rig.StatusOf(reference));
    }

    [Fact]
    public async Task PaymentInTheFileThatPayLinkDoesNotKnow_IsFlagged()
    {
        var rig = new Rig();
        rig.BillerReceived("PL-UNKNOWN0001", 55m);

        var run = await rig.RunAsync();

        var difference = Assert.Single(run.Differences);
        Assert.Equal(DifferenceKind.PaidAtBillerUnknownToPayLink, difference.Kind);
        Assert.Equal("PL-UNKNOWN0001", difference.Reference);
    }

    [Fact]
    public async Task TheRunIsStoredWithItsDifferences()
    {
        var rig = new Rig();
        await rig.PayAsync("i", "ok");

        await rig.RunAsync();

        var stored = Assert.Single(rig.Store.All);
        Assert.Equal("ELECTROCO", stored.BillerCode);
        Assert.Equal(1, stored.CheckedCount);
        Assert.Single(stored.Differences);
    }

    [Fact]
    public async Task PaymentsOfAnotherDay_AreNotCompared()
    {
        var rig = new Rig();
        await rig.PayAsync("j", "ok");

        var run = await rig.Reconciliation.RunAsync("ELECTROCO", Today.AddDays(-3));

        Assert.Equal(0, run.CheckedCount);
        Assert.Empty(run.Differences);
    }

    [Fact]
    public async Task BillerThatCannotDeliverItsFile_IsReportedAsUnavailable()
    {
        var rig = new Rig();
        rig.Electro.ReportingFails = true;

        await Assert.ThrowsAsync<BillerUnavailableException>(() => rig.RunAsync());
    }

    [Fact]
    public async Task UnknownBiller_IsNotFound() =>
        await Assert.ThrowsAsync<KeyNotFoundException>(() => new Rig().Reconciliation.RunAsync("NOPE", Today));
}
