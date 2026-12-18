using PayLink.Domain.Wallet;

namespace PayLink.Application.Wallet;

public sealed record TopUpResult(long TopUpId, decimal Amount, TopUpStatus Status, string Currency);
