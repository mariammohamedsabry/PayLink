namespace PayLink.Application.Wallet;

public sealed record WalletBalanceResult(
    long WalletId,
    string Currency,
    decimal AvailableBalance,
    decimal HeldBalance);
