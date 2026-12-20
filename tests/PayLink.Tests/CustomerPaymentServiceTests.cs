using PayLink.Application.Fees;
using PayLink.Application.Payments;
using PayLink.Domain.Billers;
using PayLink.Domain.Fees;
using PayLink.Domain.Payments;

namespace PayLink.Tests;

public class CustomerPaymentServiceTests
{
    private const long UserId = 1;
    private const long WalletId = 10;
    private const long ElectroServiceId = 100;
    private const long TopUpServiceId = 200;

    private sealed class Fixture
    {
        public FakeCatalog Catalog { get; } = new();
        public InMemoryPaymentRepository Payments { get; } = new();
        public InMemoryPaymentLedger Ledger { get; } = new();
        public ScriptedBillerGateway Electro { get; } = ScriptedBillerGateway.Always("ELECTROCO", BillerOutcome.Confirmed);
        public CustomerPaymentService Service { get; }

        public Fixture(bool electroActive = true)
        {
            Catalog.AddBiller(1, "ELECTROCO", electroActive);
            Catalog.AddService(ElectroServiceId, 1, "ELECTRICITY", InquiryMode.Live, min: 10m, max: 5_000m);
            Catalog.AddField(ElectroServiceId, "meter_number", required: true, min: 5, max: 12, type: InputFieldType.Number);
            Catalog.AddBiller(2, "TOPUPNET");
            Catalog.AddService(TopUpServiceId, 2, "MOBILE-TOPUP", InquiryMode.LocalQuote, min: 5m, max: 1_000m);
            Catalog.AddField(TopUpServiceId, "phone_number", required: true, pattern: "^01[0-25][0-9]{8}$");

            Ledger.CreateWallet(UserId, WalletId, 1000m);
            var options = new PaymentOptions { BillerTimeout = TimeSpan.FromSeconds(2) };
            var fees = new FeeCalculator(new Dictionary<string, IFeeStrategy>
            {
                ["ELECTROCO"] = new FixedFee(2.50m),
                ["TOPUPNET"] = new PercentageFee(0.015m, 1m)
            });
            var factory = new BillerGatewayFactory([Electro, ScriptedBillerGateway.Always("TOPUPNET", BillerOutcome.Accepted)]);
            var paymentService = new PaymentService(Payments, Ledger, fees, factory, options, ScriptedFraudCheck.AllowAll);
            Service = new CustomerPaymentService(Catalog, factory, fees, paymentService, Payments, options);
        }

        public static Dictionary<string, string> Meter(string value) => new() { ["meter_number"] = value };
    }

    // ---------- bill inquiry (FR-8) ----------

    [Fact]
    public async Task Inquiry_ForLiveService_ShowsBillFeeAndTotal()
    {
        var f = new Fixture();

        var result = await f.Service.InquireAsync(ElectroServiceId, Fixture.Meter("1234567"), null);

        Assert.Equal(236m, result.BillAmount);
        Assert.Equal(2.50m, result.FeeAmount);
        Assert.Equal(238.50m, result.TotalAmount);
        Assert.Equal("ELECTROCO", result.BillerCode);
    }

    [Fact]
    public async Task Inquiry_WhenBillerKnowsNoBill_ReportsNotFound()
    {
        var f = new Fixture();
        f.Electro.InquiryAnswer = new BillerInquiryResponse(false, Message: "No bill was found for this meter number.");

        await Assert.ThrowsAsync<KeyNotFoundException>(() => f.Service.InquireAsync(ElectroServiceId, Fixture.Meter("0001234"), null));
    }

    [Fact]
    public async Task Inquiry_ForLocalQuoteService_QuotesTheFeeForTheChosenAmount()
    {
        var f = new Fixture();

        var result = await f.Service.InquireAsync(TopUpServiceId, new Dictionary<string, string> { ["phone_number"] = "01012345678" }, 100m);

        Assert.Equal(100m, result.BillAmount);
        Assert.Equal(1.50m, result.FeeAmount);
        Assert.Equal(101.50m, result.TotalAmount);
    }

    [Fact]
    public async Task Inquiry_ForLocalQuoteServiceWithoutAmount_IsInvalid()
    {
        var f = new Fixture();

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            f.Service.InquireAsync(TopUpServiceId, new Dictionary<string, string> { ["phone_number"] = "01012345678" }, null));
    }

    // ---------- input validation from the catalog (FR-7) ----------

    [Fact]
    public async Task MissingRequiredInput_IsRejectedBeforeAnyMoneyMoves()
    {
        var f = new Fixture();

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            f.Service.PayAsync(UserId, ElectroServiceId, "k1", 100m, new Dictionary<string, string>()));

        Assert.Equal(1000m, f.Ledger.Available(WalletId));
        Assert.Empty(f.Payments.All);
    }

    [Theory]
    [InlineData("12")]          // too short
    [InlineData("1234567890123")] // too long
    [InlineData("12AB567")]     // not digits
    public async Task InvalidMeterNumber_IsRejected(string meter) =>
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            new Fixture().Service.PayAsync(UserId, ElectroServiceId, "k2", 100m, Fixture.Meter(meter)));

    [Fact]
    public async Task PhoneNumberNotMatchingThePattern_IsRejected() =>
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            new Fixture().Service.PayAsync(UserId, TopUpServiceId, "k3", 50m, new Dictionary<string, string> { ["phone_number"] = "12345" }));

    // ---------- paying ----------

    [Fact]
    public async Task Pay_UsesTheCatalogCodesAndCompletes()
    {
        var f = new Fixture();

        var result = await f.Service.PayAsync(UserId, ElectroServiceId, "k4", 236m, Fixture.Meter("1234567"));

        Assert.Equal(PaymentStatus.Completed, result.Status);
        Assert.Equal("ELECTROCO", f.Payments.All[0].BillerCode);
        Assert.Equal("ELECTRICITY", f.Payments.All[0].ServiceCode);
        Assert.Equal(1000m - 238.50m, f.Ledger.Available(WalletId));
    }

    [Fact]
    public async Task Pay_WithoutIdempotencyKey_IsInvalid() =>
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            new Fixture().Service.PayAsync(UserId, ElectroServiceId, " ", 100m, Fixture.Meter("1234567")));

    // FR-18: above the service's own maximum -> rejected with a clear reason, and recorded for support
    [Fact]
    public async Task AmountAboveTheServiceMaximum_IsRejectedWithAReason()
    {
        var f = new Fixture();

        var result = await f.Service.PayAsync(UserId, ElectroServiceId, "k5", 6_000m, Fixture.Meter("1234567"));

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Contains("between 10.00 and 5000.00", result.Message);
        Assert.Equal(0, f.Electro.Calls);
    }

    [Fact]
    public async Task DisabledBiller_CannotBePaid()
    {
        var f = new Fixture(electroActive: false);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            f.Service.PayAsync(UserId, ElectroServiceId, "k6", 100m, Fixture.Meter("1234567")));
        Assert.Equal(1000m, f.Ledger.Available(WalletId));
    }

    [Fact]
    public async Task UnknownService_IsNotFound() =>
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            new Fixture().Service.PayAsync(UserId, 999, "k7", 100m, Fixture.Meter("1234567")));

    // ---------- reading payments (FR-3, FR-20) ----------

    [Fact]
    public async Task CustomerCanReadOwnPaymentWithHistory_ButNotSomeoneElses()
    {
        var f = new Fixture();
        var paid = await f.Service.PayAsync(UserId, ElectroServiceId, "k8", 236m, Fixture.Meter("1234567"));

        var own = await f.Service.GetAsync(paid.Reference, UserId);
        var other = await f.Service.GetAsync(paid.Reference, 99);
        var support = await f.Service.GetAsync(paid.Reference, null);

        Assert.True(own is not null);
        Assert.Equal(PaymentStatus.Completed, own!.Payment.Status);
        Assert.Equal(4, own.History.Count);
        Assert.True(other is null);
        Assert.True(support is not null);
    }

    [Fact]
    public async Task CustomerListShowsNewestFirst()
    {
        var f = new Fixture();
        await f.Service.PayAsync(UserId, ElectroServiceId, "a", 100m, Fixture.Meter("1234567"));
        await f.Service.PayAsync(UserId, ElectroServiceId, "b", 120m, Fixture.Meter("1234567"));

        var list = await f.Service.ListAsync(UserId);

        Assert.Equal(2, list.Count);
        Assert.Equal(120m, list[0].BillAmount);
    }
}
