using PayLink.Application.Fees;
using PayLink.Application.Payments;
using PayLink.Domain.Fees;
using PayLink.Domain.Payments;

namespace PayLink.Tests;

public class PaymentServiceTests
{
    private const long UserId = 1;
    private const long WalletId = 10;

    private sealed class Fixture
    {
        public InMemoryPaymentRepository Payments { get; } = new();
        public InMemoryPaymentLedger Ledger { get; } = new();
        public ScriptedBillerGateway Electro { get; }
        public PaymentService Service { get; }

        public Fixture(ScriptedBillerGateway electro, decimal openingBalance = 1000m, TimeSpan? timeout = null)
        {
            Electro = electro;
            Ledger.CreateWallet(UserId, WalletId, openingBalance);
            var fees = new FeeCalculator(new Dictionary<string, IFeeStrategy>
            {
                ["ELECTROCO"] = new FixedFee(2.50m),
                ["TOPUPNET"] = new PercentageFee(0.015m, 1m)
            });
            Service = new PaymentService(Payments, Ledger, fees, new BillerGatewayFactory([electro]),
                new PaymentOptions { BillerTimeout = timeout ?? TimeSpan.FromSeconds(10) }, ScriptedFraudCheck.AllowAll);
        }

        public Task<PaymentResult> Pay(string key, decimal amount = 350m, long userId = UserId) => Service.PayAsync(
            new PayBillCommand(userId, "ELECTROCO", "ELECTRICITY", key, amount,
                new Dictionary<string, string> { ["meterNumber"] = "12345" }));
    }

    [Fact]
    public async Task SuccessfulPayment_CompletesAndMovesMoneyCorrectly()
    {
        var f = new Fixture(ScriptedBillerGateway.Always("ELECTROCO", BillerOutcome.Confirmed));

        var result = await f.Pay("k1");

        Assert.Equal(PaymentStatus.Completed, result.Status);
        Assert.Equal(352.50m, result.TotalAmount);
        Assert.Equal(647.50m, f.Ledger.Available(WalletId));
        Assert.Equal(0m, f.Ledger.Held(WalletId));
        Assert.Equal(350m, f.Ledger.BillerPayable());
        Assert.Equal(2.50m, f.Ledger.FeeRevenue());
    }

    // Hard case 1
    [Fact]
    public async Task SameIdempotencyKeyTwice_ChargesOnceAndReturnsFirstResult()
    {
        var f = new Fixture(ScriptedBillerGateway.Always("ELECTROCO", BillerOutcome.Confirmed));

        var first = await f.Pay("same-key");
        var second = await f.Pay("same-key");

        Assert.False(first.IsDuplicateRequest);
        Assert.True(second.IsDuplicateRequest);
        Assert.Equal(first.Reference, second.Reference);
        Assert.Equal(1, f.Electro.Calls);
        Assert.Single(f.Payments.All);
        Assert.Equal(647.50m, f.Ledger.Available(WalletId));
    }

    // Hard case 2
    [Fact]
    public async Task BillerTimeout_MakesPaymentUnknownAndKeepsMoneyHeld()
    {
        var slow = new ScriptedBillerGateway("ELECTROCO", async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new BillerPaymentResponse(BillerOutcome.Confirmed);
        });
        var f = new Fixture(slow, timeout: TimeSpan.FromMilliseconds(200));

        var result = await f.Pay("k2");

        Assert.Equal(PaymentStatus.Unknown, result.Status);
        Assert.Equal("Your payment is being processed.", result.Message);
        Assert.Equal(352.50m, f.Ledger.Held(WalletId));
        Assert.Equal(647.50m, f.Ledger.Available(WalletId));
    }

    // Hard case 3
    [Fact]
    public async Task BillerRefusal_FailsThePaymentReleasesTheHoldAndGivesAReason()
    {
        var f = new Fixture(ScriptedBillerGateway.Always("ELECTROCO", BillerOutcome.Refused, "Meter number not found"));

        var result = await f.Pay("k3");

        Assert.Equal(PaymentStatus.Refunded, result.Status);
        Assert.Contains("Meter number not found", result.Message);
        Assert.Equal(1000m, f.Ledger.Available(WalletId));
        Assert.Equal(0m, f.Ledger.Held(WalletId));
        Assert.Contains(f.Payments.All[0].History, h => h.To == PaymentStatus.Failed);
    }

    // Hard case 4
    [Fact]
    public async Task TwoSimultaneousPayments_WhenBalanceCoversOnlyOne_OneSucceedsOneIsRejected()
    {
        var f = new Fixture(ScriptedBillerGateway.Always("ELECTROCO", BillerOutcome.Confirmed), openingBalance: 500m);

        var results = await Task.WhenAll(f.Pay("a"), f.Pay("b"));

        Assert.Single(results, r => r.Status == PaymentStatus.Completed);
        Assert.Single(results, r => r.Status == PaymentStatus.Rejected);
        Assert.Equal(147.50m, f.Ledger.Available(WalletId));
        Assert.True(f.Ledger.Available(WalletId) >= 0);
    }

    // Hard case 6
    [Fact]
    public async Task DuplicateCallback_CompletesOnceAndIgnoresTheSecond()
    {
        var f = new Fixture(ScriptedBillerGateway.Always("ELECTROCO", BillerOutcome.Accepted));
        var pending = await f.Pay("k6");
        Assert.Equal(PaymentStatus.SentToBiller, pending.Status);

        var first = await f.Service.HandleBillerCallbackAsync(pending.Reference, success: true, reason: null);
        var second = await f.Service.HandleBillerCallbackAsync(pending.Reference, success: true, reason: null);

        Assert.Equal(CallbackOutcome.Applied, first);
        Assert.Equal(CallbackOutcome.Ignored, second);
        Assert.Equal(PaymentStatus.Completed, f.Payments.All[0].Status);
        Assert.Equal(350m, f.Ledger.BillerPayable());
        Assert.Equal(647.50m, f.Ledger.Available(WalletId));
    }

    [Fact]
    public async Task UnknownPayment_LaterRefusedByBiller_IsFailedThenRefunded()
    {
        var slow = new ScriptedBillerGateway("ELECTROCO", async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new BillerPaymentResponse(BillerOutcome.Confirmed);
        });
        var f = new Fixture(slow, timeout: TimeSpan.FromMilliseconds(100));
        var unknown = await f.Pay("k7");

        var outcome = await f.Service.HandleBillerCallbackAsync(unknown.Reference, success: false, reason: "Biller has no such payment");

        Assert.Equal(CallbackOutcome.Applied, outcome);
        Assert.Equal(PaymentStatus.Refunded, f.Payments.All[0].Status);
        Assert.Equal(1000m, f.Ledger.Available(WalletId));
    }

    [Fact]
    public async Task InsufficientFunds_RejectsWithoutCallingTheBiller()
    {
        var f = new Fixture(ScriptedBillerGateway.Always("ELECTROCO", BillerOutcome.Confirmed), openingBalance: 100m);

        var result = await f.Pay("k8");

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Equal(0, f.Electro.Calls);
        Assert.Equal(100m, f.Ledger.Available(WalletId));
    }

    [Theory]
    [InlineData(4.99)]
    [InlineData(10000.01)]
    public async Task AmountOutsideLimits_IsRejectedWithAClearReason(double amount)
    {
        var f = new Fixture(ScriptedBillerGateway.Always("ELECTROCO", BillerOutcome.Confirmed), openingBalance: 50000m);

        var result = await f.Pay("k9", (decimal)amount);

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Contains("between 5.00 and 10000.00", result.Message);
        Assert.Equal(0, f.Electro.Calls);
        Assert.Equal(50000m, f.Ledger.Available(WalletId));
    }

    [Fact]
    public async Task BillerWithoutAnIntegration_FailsBeforeAnyMoneyIsHeld()
    {
        var f = new Fixture(ScriptedBillerGateway.Always("ELECTROCO", BillerOutcome.Confirmed));

        await Assert.ThrowsAsync<KeyNotFoundException>(() => f.Service.PayAsync(
            new PayBillCommand(UserId, "TOPUPNET", "MOBILE", "k10", 100m, new Dictionary<string, string>())));

        Assert.Empty(f.Payments.All);
        Assert.Equal(1000m, f.Ledger.Available(WalletId));
        Assert.Equal(0m, f.Ledger.Held(WalletId));
    }

    [Fact]
    public async Task CustomerWithoutAWallet_IsNotFound()
    {
        var f = new Fixture(ScriptedBillerGateway.Always("ELECTROCO", BillerOutcome.Confirmed));

        await Assert.ThrowsAsync<KeyNotFoundException>(() => f.Pay("k11", 100m, userId: 77));
    }

    [Fact]
    public async Task CallbackForUnknownReference_ReportsNotFound()
    {
        var f = new Fixture(ScriptedBillerGateway.Always("ELECTROCO", BillerOutcome.Confirmed));

        Assert.Equal(CallbackOutcome.NotFound, await f.Service.HandleBillerCallbackAsync("PL-NOPE", true, null));
    }
}
