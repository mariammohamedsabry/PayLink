using PayLink.Application.Fees;
using PayLink.Application.Payments;
using PayLink.Domain.Fees;
using PayLink.Domain.Payments;

namespace PayLink.Tests;

// Hard case 8: a new biller is only a new adapter and some configuration; PaymentService and the other modules stay as they are.
public class NewBillerTests
{
    // A biller that did not exist when PaymentService was written, with its own protocol hidden inside the adapter.
    private sealed class GasCoGateway : IBillerGateway
    {
        public string BillerCode => "GASCO";
        public string? LastCustomerNumber { get; private set; }

        public Task<BillerInquiryResponse> InquireAsync(BillerInquiryRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new BillerInquiryResponse(true, 80m));

        public Task<BillerPaymentResponse> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken)
        {
            LastCustomerNumber = request.Inputs["customer_number"];
            return Task.FromResult(new BillerPaymentResponse(BillerOutcome.Confirmed));
        }
    }

    [Fact]
    public async Task ABrandNewBiller_IsPaidThroughTheSameCodeWithOnlyAnAdapterAndAFeeRule()
    {
        var ledger = new InMemoryPaymentLedger();
        ledger.CreateWallet(1, 10, 500m);
        var payments = new InMemoryPaymentRepository();
        var gasCo = new GasCoGateway();
        var fees = new FeeCalculator(new Dictionary<string, IFeeStrategy> { ["GASCO"] = new FixedFee(3m) });
        var service = new PaymentService(payments, ledger, fees, new BillerGatewayFactory([gasCo]), new PaymentOptions(), ScriptedFraudCheck.AllowAll);

        var result = await service.PayAsync(new PayBillCommand(
            1, "GASCO", "GAS", "gas-1", 80m, new Dictionary<string, string> { ["customer_number"] = "998877" }));

        Assert.Equal(PaymentStatus.Completed, result.Status);
        Assert.Equal(83m, result.TotalAmount);
        Assert.Equal("998877", gasCo.LastCustomerNumber);
        Assert.Equal(417m, ledger.Available(10));
    }

    [Fact]
    public void TheFactory_FindsTheNewBillerNextToTheOldOnes()
    {
        var factory = new BillerGatewayFactory([
            ScriptedBillerGateway.Always("ELECTROCO", BillerOutcome.Confirmed),
            new GasCoGateway()]);

        Assert.Equal("GASCO", factory.Get("gasco").BillerCode);
        Assert.Equal("ELECTROCO", factory.Get("ELECTROCO").BillerCode);
    }
}
