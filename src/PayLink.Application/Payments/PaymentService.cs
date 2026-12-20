using PayLink.Application.Abstractions;
using PayLink.Application.Fees;
using PayLink.Application.Fraud;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;

namespace PayLink.Application.Payments;

// Orchestrates section 2.2 of the brief: limits, fee, hold, biller call, confirmation.
public sealed class PaymentService
{
    private readonly IPaymentRepository _payments;
    private readonly IPaymentLedger _ledger;
    private readonly IFeeCalculator _fees;
    private readonly IBillerGatewayFactory _gateways;
    private readonly PaymentOptions _options;
    private readonly IFraudCheck _fraud;
    private readonly List<IPaymentObserver> _observers;
    private readonly IAgentDirectory? _agents;

    public PaymentService(
        IPaymentRepository payments,
        IPaymentLedger ledger,
        IFeeCalculator fees,
        IBillerGatewayFactory gateways,
        PaymentOptions options,
        IFraudCheck fraud,
        IEnumerable<IPaymentObserver>? observers = null,
        IAgentDirectory? agents = null)
    {
        _fraud = fraud;
        _observers = observers?.ToList() ?? [];
        _agents = agents;
        _payments = payments;
        _ledger = ledger;
        _fees = fees;
        _gateways = gateways;
        _options = options;
    }

    public async Task<PaymentResult> PayAsync(PayBillCommand command, CancellationToken cancellationToken = default)
    {
        var walletId = await _ledger.GetWalletIdAsync(command.CustomerUserId, cancellationToken)
            ?? throw new KeyNotFoundException("The customer has no wallet.");

        // Resolve the integration before any money moves: a biller without an adapter must fail here, not after the hold.
        var gateway = _gateways.Get(command.BillerCode);

        if (command.AgentUserId is not null)
        {
            var agentWalletId = _agents is null ? null : await _agents.GetAgentWalletIdAsync(command.AgentUserId.Value, cancellationToken);
            if (agentWalletId is null) throw new KeyNotFoundException("The agent was not found.");
        }

        var fee = _fees.Calculate(command.BillerCode, command.Amount);
        var newPayment = Payment.Create(command.CustomerUserId, walletId, command.BillerCode, command.ServiceCode,
            command.IdempotencyKey, command.Amount, fee, command.AgentUserId);

        // Hard case 1: the same key twice returns the first result and never charges again.
        var (payment, created) = await _payments.AddIfAbsentAsync(newPayment, cancellationToken);
        if (!created) return ToResult(payment, isDuplicate: true);

        // The global limits (5 to 10,000 EGP) can be narrowed by the service's own limits from the catalog.
        var minimum = Math.Max(_options.MinimumPayment, command.MinimumAmount ?? 0m);
        var maximum = Math.Min(_options.MaximumPayment, command.MaximumAmount ?? decimal.MaxValue);
        if (command.Amount < minimum || command.Amount > maximum)
            return await RejectAsync(payment, $"The amount must be between {minimum:0.00} and {maximum:0.00} EGP.", cancellationToken);

        // Fraud checks (section 2.2, step 4): blocked account, daily limit, velocity.
        var decision = await _fraud.CheckAsync(command.CustomerUserId, command.Amount, cancellationToken);
        if (!decision.Allowed)
            return await RejectAsync(payment, decision.Reason ?? "The payment was rejected by the fraud checks.", cancellationToken);

        // Hard case 4: check-and-hold is one atomic ledger operation, so only one of two simultaneous payments gets the money.
        var held = await _ledger.TryHoldFundsAsync(walletId, payment.PaymentId, payment.TotalAmount, cancellationToken);
        if (!held) return await RejectAsync(payment, "Insufficient funds in the wallet.", cancellationToken);

        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        await _payments.SaveAsync(payment, cancellationToken);

        var request = new BillerPaymentRequest(payment.Reference, payment.ServiceCode, command.Inputs, payment.BillAmount);
        var response = await CallBillerAsync(gateway, request, cancellationToken);

        if (response is null)
        {
            // Hard case 2: no answer in time. Money stays held and the payment is never refunded automatically.
            payment.MarkUnknown();
            payment.PlanStatusCheck(_options.UnknownRetryOffsets);
            await _payments.SaveAsync(payment, cancellationToken);
        }
        else if (response.Outcome == BillerOutcome.Confirmed)
        {
            await CompleteAsync(payment, cancellationToken);
        }
        else if (response.Outcome == BillerOutcome.Refused)
        {
            // Hard case 3: the biller refused, so the hold is released and the customer gets a clear reason.
            await FailAndRefundAsync(payment, response.Message ?? response.ErrorCode ?? "The biller refused the payment.", cancellationToken);
        }
        // Accepted: an asynchronous biller will call back later; the payment stays SentToBiller.

        return ToResult(payment);
    }

    // Used for TopUpNet callbacks and later for retries and reconciliation.
    public async Task<CallbackOutcome> HandleBillerCallbackAsync(
        string reference, bool success, string? reason, CancellationToken cancellationToken = default)
    {
        var payment = await _payments.GetByReferenceAsync(reference, cancellationToken);
        if (payment is null) return CallbackOutcome.NotFound;

        // Hard case 6: a second callback (or one for an already final payment) changes nothing.
        if (payment.Status is not (PaymentStatus.SentToBiller or PaymentStatus.Unknown)) return CallbackOutcome.Ignored;

        if (success) await CompleteAsync(payment, cancellationToken);
        else await FailAndRefundAsync(payment, reason ?? "The biller reported a failure.", cancellationToken);

        return CallbackOutcome.Applied;
    }

    private async Task CompleteAsync(Payment payment, CancellationToken cancellationToken)
    {
        // The agent's commission is paid only now, when the payment completes.
        var (agentWalletId, commission) = await CalculateCommissionAsync(payment, cancellationToken);

        await _ledger.FinaliseHoldAsync(payment.PaymentId, payment.BillAmount, payment.FeeAmount,
            commission > 0 ? agentWalletId : null, commission, cancellationToken);
        payment.Complete();
        await _payments.SaveAsync(payment, cancellationToken);
        await NotifyObserversAsync(payment, cancellationToken);
    }

    // Section 2.6: the agent earns a share of PayLink's fee, only when the payment was made at an agent's terminal.
    private async Task<(long? AgentWalletId, decimal Commission)> CalculateCommissionAsync(Payment payment, CancellationToken cancellationToken)
    {
        if (payment.AgentUserId is null || _agents is null || payment.FeeAmount <= 0) return (null, 0m);

        var agentWalletId = await _agents.GetAgentWalletIdAsync(payment.AgentUserId.Value, cancellationToken);
        return agentWalletId is null ? (null, 0m) : (agentWalletId, Money.Round(payment.FeeAmount * _options.AgentCommissionRate));
    }

    // A payment that stops before any money moves: Rejected with the reason the customer sees.
    private async Task<PaymentResult> RejectAsync(Payment payment, string reason, CancellationToken cancellationToken)
    {
        payment.Reject(reason);
        await _payments.SaveAsync(payment, cancellationToken);
        return ToResult(payment);
    }

    private async Task FailAndRefundAsync(Payment payment, string reason, CancellationToken cancellationToken)
    {
        payment.Fail(reason);
        await _payments.SaveAsync(payment, cancellationToken);

        await _ledger.ReleaseHoldAsync(payment.PaymentId, cancellationToken);
        payment.Refund();
        await _payments.SaveAsync(payment, cancellationToken);
        await NotifyObserversAsync(payment, cancellationToken);
    }

    // An observer that fails must never change the outcome of a payment.
    private async Task NotifyObserversAsync(Payment payment, CancellationToken cancellationToken)
    {
        foreach (var observer in _observers)
        {
            try
            {
                await observer.OnPaymentChangedAsync(payment, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // Swallowed on purpose: the payment is already final.
            }
        }
    }

    // Returns null when the biller did not answer in time or the call itself broke: we cannot know whether it was paid.
    private async Task<BillerPaymentResponse?> CallBillerAsync(
        IBillerGateway gateway, BillerPaymentRequest request, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.BillerTimeout);
        try
        {
            return await gateway.PayAsync(request, timeout.Token).WaitAsync(_options.BillerTimeout, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static PaymentResult ToResult(Payment payment, bool isDuplicate = false) => new(
        payment.Reference,
        payment.Status,
        payment.BillAmount,
        payment.FeeAmount,
        payment.TotalAmount,
        MessageFor(payment),
        isDuplicate);

    private static string MessageFor(Payment payment) => payment.Status switch
    {
        PaymentStatus.Completed => "Payment completed.",
        PaymentStatus.Rejected => payment.FailureReason ?? "Payment rejected.",
        PaymentStatus.Failed or PaymentStatus.Refunded => $"Payment failed and your money was returned: {payment.FailureReason}",
        PaymentStatus.Unknown or PaymentStatus.SentToBiller or PaymentStatus.FundsHeld or PaymentStatus.Initiated =>
            "Your payment is being processed.",
        _ => "Unknown status."
    };
}
