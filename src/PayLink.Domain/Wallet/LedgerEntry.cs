namespace PayLink.Domain.Wallet;

public class LedgerEntry
{
    private LedgerEntry() { } // For Entity Framework Core.

    internal LedgerEntry(long? walletId, AccountCategory accountCategory, LedgerDirection direction, decimal amount)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount), "Ledger amount must be positive.");
        WalletId = walletId;
        AccountCategory = accountCategory;
        Direction = direction;
        Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    }

    public long LedgerEntryId { get; private set; }
    public long JournalTransactionId { get; private set; }
    public long? WalletId { get; private set; }
    public AccountCategory AccountCategory { get; private set; }
    public LedgerDirection Direction { get; private set; }
    public decimal Amount { get; private set; }
}
