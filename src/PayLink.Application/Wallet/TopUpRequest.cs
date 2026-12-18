using PayLink.Domain.Wallet;

namespace PayLink.Application.Wallet;

public sealed record TopUpRequest(
    long OwnerUserId,
    decimal Amount,
    TopUpMethod Method,
    long? AgentUserId = null);
