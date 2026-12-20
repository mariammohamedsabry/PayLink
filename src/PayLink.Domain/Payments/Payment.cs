using PayLink.Domain.Common;

namespace PayLink.Domain.Payments;

public class Payment
{
    private readonly List<PaymentStatusChange> _history = [];

    private Payment() { } // For Entity Framework Core.

    private Payment(long customerUserId, long walletId, string billerCode, string serviceCode,
        string idempotencyKey, decimal billAmount, decimal feeAmount, long? agentUserId)
    {
        AgentUserId = agentUserId;
        CustomerUserId = customerUserId;
        WalletId = walletId;
        BillerCode = billerCode;
        ServiceCode = serviceCode;
        IdempotencyKey = idempotencyKey;
        BillAmount = billAmount;
        FeeAmount = feeAmount;
        Reference = "PL-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        Status = PaymentStatus.Initiated;
        CreatedAt = UpdatedAt = DateTime.UtcNow;
        _history.Add(new PaymentStatusChange(null, PaymentStatus.Initiated, "Payment created"));
    }

    public long PaymentId { get; private set; }
    public string Reference { get; private set; } = null!;
    public long CustomerUserId { get; private set; }
    public long WalletId { get; private set; }
    public string BillerCode { get; private set; } = null!;
    public string ServiceCode { get; private set; } = null!;
    public string IdempotencyKey { get; private set; } = null!;
    public long? AgentUserId { get; private set; }
    public decimal BillAmount { get; private set; }
    public decimal FeeAmount { get; private set; }
    public decimal TotalAmount => BillAmount + FeeAmount;
    public PaymentStatus Status { get; private set; }
    public string? FailureReason { get; private set; }

    // An Unknown payment is asked about again after 1, 5 and 15 minutes (section 2.6); then it waits for reconciliation.
    public int StatusChecks { get; private set; }
    public DateTime? NextStatusCheckAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public IReadOnlyCollection<PaymentStatusChange> History => _history.AsReadOnly();

    public static Payment Create(long customerUserId, long walletId, string billerCode, string serviceCode,
        string idempotencyKey, decimal billAmount, decimal feeAmount, long? agentUserId = null)
    {
        if (agentUserId is <= 0) throw new ArgumentOutOfRangeException(nameof(agentUserId));
        if (customerUserId <= 0) throw new ArgumentOutOfRangeException(nameof(customerUserId));
        if (walletId <= 0) throw new ArgumentOutOfRangeException(nameof(walletId));
        if (string.IsNullOrWhiteSpace(billerCode)) throw new ArgumentException("Biller code is required.", nameof(billerCode));
        if (string.IsNullOrWhiteSpace(serviceCode)) throw new ArgumentException("Service code is required.", nameof(serviceCode));
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 100)
            throw new ArgumentException("An idempotency key of 1 to 100 characters is required.", nameof(idempotencyKey));
        if (billAmount <= 0 || Money.Round(billAmount) != billAmount)
            throw new ArgumentOutOfRangeException(nameof(billAmount), "Amount must be positive with at most two decimal places.");
        if (feeAmount < 0 || Money.Round(feeAmount) != feeAmount)
            throw new ArgumentOutOfRangeException(nameof(feeAmount), "Fee must be zero or positive with at most two decimal places.");

        return new Payment(customerUserId, walletId, billerCode.Trim(), serviceCode.Trim(), idempotencyKey.Trim(), billAmount, feeAmount, agentUserId);
    }

    public void MarkFundsHeld() => MoveTo(PaymentStatus.FundsHeld, "Funds held in wallet");

    public void Reject(string reason)
    {
        RequireReason(reason);
        FailureReason = reason;
        MoveTo(PaymentStatus.Rejected, reason);
    }

    public void MarkSentToBiller() => MoveTo(PaymentStatus.SentToBiller, "Request sent to biller");

    public void Complete(string? reason = null) => MoveTo(PaymentStatus.Completed, reason ?? "Biller confirmed");

    public void Fail(string reason)
    {
        RequireReason(reason);
        FailureReason = reason;
        MoveTo(PaymentStatus.Failed, reason);
    }

    public void MarkUnknown(string? reason = null) => MoveTo(PaymentStatus.Unknown, reason ?? "No answer from biller within the timeout");

    public void Refund(string? reason = null) => MoveTo(PaymentStatus.Refunded, reason ?? "Hold released to the wallet");

    // offsets are measured from the moment the payment became Unknown, e.g. 1, 5 and 15 minutes.
    public void PlanStatusCheck(IReadOnlyList<TimeSpan> offsets)
    {
        if (Status != PaymentStatus.Unknown)
            throw new InvalidOperationException("Only an Unknown payment is checked again.");

        if (StatusChecks >= offsets.Count)
        {
            NextStatusCheckAt = null;
            return;
        }

        var unknownSince = _history.Last(change => change.To == PaymentStatus.Unknown).ChangedAt;
        NextStatusCheckAt = unknownSince + offsets[StatusChecks];
    }

    // The biller did not know the payment yet: count the check and plan the next one.
    public void RecordStatusCheck(IReadOnlyList<TimeSpan> offsets)
    {
        if (Status != PaymentStatus.Unknown)
            throw new InvalidOperationException("Only an Unknown payment is checked again.");

        StatusChecks++;
        UpdatedAt = DateTime.UtcNow;
        PlanStatusCheck(offsets);
    }

    private void MoveTo(PaymentStatus next, string reason)
    {
        if (!PaymentLifecycle.CanTransition(Status, next))
            throw new InvalidPaymentTransitionException(Status, next);

        if (next != PaymentStatus.Unknown) NextStatusCheckAt = null;

        _history.Add(new PaymentStatusChange(Status, next, reason));
        Status = next;
        UpdatedAt = DateTime.UtcNow;
    }

    private static void RequireReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
    }
}
