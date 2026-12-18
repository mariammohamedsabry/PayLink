namespace PayLink.Domain.Wallet;

public class Wallet
{
    private Wallet() { } // For Entity Framework Core.

    public Wallet(long ownerUserId, string currency = "EGP")
    {
        if (ownerUserId <= 0) throw new ArgumentOutOfRangeException(nameof(ownerUserId));
        if (currency != "EGP") throw new ArgumentException("PayLink wallets use EGP.", nameof(currency));
        OwnerUserId = ownerUserId;
        Currency = currency;
        CreatedAt = DateTime.UtcNow;
    }

    public long WalletId { get; private set; }
    public long OwnerUserId { get; private set; }
    public string Currency { get; private set; } = "EGP";
    public DateTime CreatedAt { get; private set; }

    // Balances are projections of posted ledger entries, never stored or overwritten.
    public decimal GetAvailableBalance(IEnumerable<LedgerEntry> entries) =>
        GetNetBalance(entries, AccountCategory.CustomerWalletLiability);

    public decimal GetHeldBalance(IEnumerable<LedgerEntry> entries) =>
        GetNetBalance(entries, AccountCategory.HeldFunds);

    private decimal GetNetBalance(IEnumerable<LedgerEntry> entries, AccountCategory category) =>
        entries.Where(e => e.WalletId == WalletId && e.AccountCategory == category)
            .Sum(e => e.Direction == LedgerDirection.Credit ? e.Amount : -e.Amount);
}
