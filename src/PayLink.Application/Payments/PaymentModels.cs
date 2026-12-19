using PayLink.Domain.Payments;

namespace PayLink.Application.Payments;

public sealed record PayBillCommand(
    long CustomerUserId,
    string BillerCode,
    string ServiceCode,
    string IdempotencyKey,
    decimal Amount,
    IReadOnlyDictionary<string, string> Inputs,
    decimal? MinimumAmount = null,
    decimal? MaximumAmount = null,
    long? AgentUserId = null);

public sealed record PaymentResult(
    string Reference,
    PaymentStatus Status,
    decimal BillAmount,
    decimal FeeAmount,
    decimal TotalAmount,
    string Message,
    bool IsDuplicateRequest);

public enum CallbackOutcome { Applied, Ignored, NotFound }

public sealed record InquiryResult(
    long ServiceId,
    string BillerCode,
    string ServiceCode,
    decimal BillAmount,
    decimal FeeAmount,
    decimal TotalAmount,
    string Currency);

public sealed record PaymentSummary(
    string Reference,
    string BillerCode,
    string ServiceCode,
    decimal BillAmount,
    decimal FeeAmount,
    decimal TotalAmount,
    PaymentStatus Status,
    string? FailureReason,
    DateTime CreatedAt);

public sealed record PaymentHistoryItem(PaymentStatus? From, PaymentStatus To, string? Reason, DateTime ChangedAt);

public sealed record PaymentDetails(PaymentSummary Payment, IReadOnlyList<PaymentHistoryItem> History);
