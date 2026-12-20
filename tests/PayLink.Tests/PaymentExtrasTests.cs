using PayLink.Application.Abstractions;
using PayLink.Application.Fees;
using PayLink.Application.Fraud;
using PayLink.Application.Notifications;
using PayLink.Application.Payments;
using PayLink.Domain.Fees;
using PayLink.Domain.Notifications;
using PayLink.Domain.Payments;

namespace PayLink.Tests;

// Fraud checks, agent commission and notifications wired into the payment flow.
public class PaymentExtrasTests
{
    private const long CustomerId = 1;
    private const long CustomerWallet = 10;
    private const long AgentId = 2;
    private const long AgentWallet = 20;
    private const long OtherCustomerId = 3;

    private sealed class Rig
    {
        public InMemoryPaymentRepository Payments { get; } = new();
        public InMemoryPaymentLedger Ledger { get; } = new();
        public InMemoryNotificationStore Notifications { get; } = new();
        public MutableTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero));
        public ScriptedBillerGateway Electro { get; }
        public PaymentService Service { get; }

        public Rig(IFraudCheck? fraud = null, BillerOutcome outcome = BillerOutcome.Confirmed, decimal fee = 2.50m,
            IPaymentObserver? extraObserver = null)
        {
            Electro = ScriptedBillerGateway.Always("ELECTROCO", outcome, outcome == BillerOutcome.Refused ? "Meter number not found" : null);
            Ledger.CreateWallet(CustomerId, CustomerWallet, 1000m);
            Ledger.CreateWallet(AgentId, AgentWallet, 0.01m);
            Ledger.CreateWallet(OtherCustomerId, 30, 500m);

            var fees = new FeeCalculator(new Dictionary<string, IFeeStrategy> { ["ELECTROCO"] = new FixedFee(fee) });
            List<IPaymentObserver> observers = [new PaymentNotificationObserver(Notifications, Clock)];
            if (extraObserver is not null) observers.Insert(0, extraObserver);

            Service = new PaymentService(Payments, Ledger, fees, new BillerGatewayFactory([Electro]), new PaymentOptions(),
                fraud ?? ScriptedFraudCheck.AllowAll, observers, new FakeAgentDirectory(Ledger, AgentId));
        }

        public Task<PaymentResult> Pay(string key, decimal amount = 350m, long? agent = null) => Service.PayAsync(
            new PayBillCommand(CustomerId, "ELECTROCO", "ELECTRICITY", key, amount,
                new Dictionary<string, string> { ["meter_number"] = "1234567" }, AgentUserId: agent));
    }

    // ---------- fraud checks in the flow ----------

    [Fact]
    public async Task PaymentDeniedByFraudChecks_IsRejectedWithoutHoldOrBillerCall()
    {
        var rig = new Rig(fraud: new ScriptedFraudCheck(FraudDecision.Deny("The account is blocked. Please contact support.")));

        var result = await rig.Pay("f1");

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Equal("The account is blocked. Please contact support.", result.Message);
        Assert.Equal(0, rig.Electro.Calls);
        Assert.Equal(1000m, rig.Ledger.Available(CustomerWallet));
        Assert.Equal(0m, rig.Ledger.Held(CustomerWallet));
        Assert.Empty(rig.Notifications.All);
    }

    [Fact]
    public async Task PaymentAllowedByFraudChecks_Completes()
    {
        var rig = new Rig(fraud: new ScriptedFraudCheck(FraudDecision.Allow));

        var result = await rig.Pay("f2");

        Assert.Equal(PaymentStatus.Completed, result.Status);
    }

    // ---------- agent commission (FR-17) ----------

    [Fact]
    public async Task AgentPayment_PaysFortyPercentOfTheFeeToTheAgentWallet()
    {
        var rig = new Rig();

        var result = await rig.Pay("a1", agent: AgentId);

        Assert.Equal(PaymentStatus.Completed, result.Status);
        Assert.Equal(1.01m, rig.Ledger.Available(AgentWallet));   // 0.01 opening + 40% of 2.50
        Assert.Equal(1.50m, rig.Ledger.FeeRevenue());              // PayLink keeps the other 60%
        Assert.Equal(AgentId, rig.Payments.All[0].AgentUserId);
    }

    [Fact]
    public async Task PaymentWithoutAnAgent_PaysNoCommission()
    {
        var rig = new Rig();

        await rig.Pay("a2");

        Assert.Equal(0.01m, rig.Ledger.Available(AgentWallet));
        Assert.Equal(2.50m, rig.Ledger.FeeRevenue());
    }

    [Fact]
    public async Task Commission_IsNotPaidWhenTheBillerRefuses()
    {
        var rig = new Rig(outcome: BillerOutcome.Refused);

        var result = await rig.Pay("a3", agent: AgentId);

        Assert.Equal(PaymentStatus.Refunded, result.Status);
        Assert.Equal(0.01m, rig.Ledger.Available(AgentWallet));
        Assert.Equal(0m, rig.Ledger.FeeRevenue());
    }

    [Fact]
    public async Task Commission_IsRoundedToTwoDecimals()
    {
        var rig = new Rig(fee: 3.33m);

        await rig.Pay("a4", agent: AgentId);

        Assert.Equal(1.34m, rig.Ledger.Available(AgentWallet));    // 0.01 + round(3.33 * 0.40 = 1.332) = 1.33
        Assert.Equal(2.00m, rig.Ledger.FeeRevenue());              // 3.33 - 1.33
    }

    [Fact]
    public async Task NoFee_MeansNoCommission()
    {
        var rig = new Rig(fee: 0m);

        var result = await rig.Pay("a5", agent: AgentId);

        Assert.Equal(PaymentStatus.Completed, result.Status);
        Assert.Equal(0.01m, rig.Ledger.Available(AgentWallet));
    }

    [Fact]
    public async Task UserWhoIsNotAnAgent_IsNotFoundBeforeAnyMoneyMoves()
    {
        var rig = new Rig();

        await Assert.ThrowsAsync<KeyNotFoundException>(() => rig.Pay("a6", agent: OtherCustomerId));

        Assert.Empty(rig.Payments.All);
        Assert.Equal(1000m, rig.Ledger.Available(CustomerWallet));
    }

    // ---------- notifications (FR-22) ----------

    [Fact]
    public async Task CompletedPayment_QueuesAnSmsAndAPushMessage()
    {
        var rig = new Rig();

        var result = await rig.Pay("n1");

        Assert.Equal(2, rig.Notifications.All.Count);
        Assert.Contains(rig.Notifications.All, n => n.Channel == NotificationChannel.Sms);
        Assert.Contains(rig.Notifications.All, n => n.Channel == NotificationChannel.Push);
        Assert.Contains("was completed", rig.Notifications.All[0].Message);
        Assert.Contains(result.Reference, rig.Notifications.All[0].Message);
        Assert.Equal(CustomerId, rig.Notifications.All[0].UserId);
    }

    [Fact]
    public async Task FailedPayment_QueuesMessagesWithTheReasonAndTheRefund()
    {
        var rig = new Rig(outcome: BillerOutcome.Refused);

        await rig.Pay("n2");

        Assert.Equal(2, rig.Notifications.All.Count);
        Assert.Contains("Meter number not found", rig.Notifications.All[0].Message);
        Assert.Contains("returned to your wallet", rig.Notifications.All[0].Message);
    }

    [Fact]
    public async Task RejectedPayment_SendsNoNotification()
    {
        var rig = new Rig();

        await rig.Pay("n3", amount: 4m);

        Assert.Empty(rig.Notifications.All);
    }

    [Fact]
    public async Task BrokenObserver_NeverChangesThePaymentOutcome()
    {
        var rig = new Rig(extraObserver: new ThrowingObserver());

        var result = await rig.Pay("n4");

        Assert.Equal(PaymentStatus.Completed, result.Status);
        Assert.Equal(647.50m, rig.Ledger.Available(CustomerWallet));
    }

    // Hard case 5: the SMS provider is down when a payment completes
    [Fact]
    public async Task SmsProviderDown_PaymentStillCompletesAndTheSmsEndsUndelivered()
    {
        var rig = new Rig();
        var sms = new ScriptedSender(NotificationChannel.Sms, () => true);
        var push = new ScriptedSender(NotificationChannel.Push, () => false);
        var delivery = new NotificationDeliveryService(rig.Notifications, [sms, push], new NotificationOptions(), rig.Clock);

        var result = await rig.Pay("h5");
        Assert.Equal(PaymentStatus.Completed, result.Status);

        await delivery.ProcessDueAsync();                      // attempt 1
        rig.Clock.Advance(TimeSpan.FromSeconds(10));
        await delivery.ProcessDueAsync();                      // retry 1
        rig.Clock.Advance(TimeSpan.FromSeconds(30));
        await delivery.ProcessDueAsync();                      // retry 2
        rig.Clock.Advance(TimeSpan.FromMinutes(2));
        await delivery.ProcessDueAsync();                      // retry 3
        var attemptedAfterwards = await delivery.ProcessDueAsync();

        var smsMessage = rig.Notifications.All.Single(n => n.Channel == NotificationChannel.Sms);
        var pushMessage = rig.Notifications.All.Single(n => n.Channel == NotificationChannel.Push);
        Assert.Equal(PaymentStatus.Completed, rig.Payments.All[0].Status);
        Assert.Equal(4, sms.Calls);
        Assert.Equal(NotificationStatus.Undelivered, smsMessage.Status);
        Assert.Equal("The provider is down.", smsMessage.LastError);
        Assert.Equal(NotificationStatus.Sent, pushMessage.Status);
        Assert.Equal(1, push.Calls);
        Assert.Equal(0, attemptedAfterwards);
    }
}
