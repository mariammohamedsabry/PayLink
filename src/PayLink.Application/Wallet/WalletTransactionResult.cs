using PayLink.Domain.Wallet;

namespace PayLink.Application.Wallet;

public sealed record WalletLedgerEntryResult(
    long JournalTransactionId,
    long? WalletId,
    AccountCategory AccountCategory,
    LedgerDirection Direction,
    decimal Amount);
