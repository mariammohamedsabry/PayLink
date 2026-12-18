using PayLink.Domain.Payments;

namespace PayLink.Application.Payments;

public sealed record PayBillCommand(
    long CustomerUserId,
    string BillerCode,
    string ServiceCode,
    string IdempotencyKey,
    decimal Amount,
    IReadOnlyDictionary<string, string> Inputs);

public sealed record PaymentResult(
    string Reference,
    PaymentStatus Status,
    decimal BillAmount,
    decimal FeeAmount,
    decimal TotalAmount,
    string Message,
    bool IsDuplicateRequest);

public enum CallbackOutcome { Applied, Ignored, NotFound }
