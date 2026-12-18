namespace PayLink.Application.Accounts;

public sealed record RegistrationResult(long UserId, long WalletId, string Currency);
