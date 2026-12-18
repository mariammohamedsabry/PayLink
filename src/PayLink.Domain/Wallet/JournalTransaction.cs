namespace PayLink.Domain.Wallet;

public class JournalTransaction
{
    private readonly List<LedgerEntry> _entries = [];
    private JournalTransaction() { } // For Entity Framework Core.

    private JournalTransaction(JournalType type, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A journal reason is required.", nameof(reason));
        Type = type;
        Reason = reason.Trim();
        PostedAt = DateTime.UtcNow;
    }

    public long JournalTransactionId { get; private set; }
    public JournalType Type { get; private set; }
    public string Reason { get; private set; } = null!;
    public DateTime PostedAt { get; private set; }
    public IReadOnlyCollection<LedgerEntry> Entries => _entries.AsReadOnly();

    public static JournalTransaction CreateTopUp(long walletId, decimal amount, string reason = "Wallet top-up")
    {
        ValidateWalletAndAmount(walletId, amount);
        var journal = new JournalTransaction(JournalType.TopUp, reason);
        journal.Add(null, AccountCategory.FundingTopUpClearing, LedgerDirection.Debit, amount);
        journal.Add(walletId, AccountCategory.CustomerWalletLiability, LedgerDirection.Credit, amount);
        return journal;
    }

    public static JournalTransaction CreateHold(long walletId, decimal amount, string reason)
    {
        ValidateWalletAndAmount(walletId, amount);
        var journal = new JournalTransaction(JournalType.Hold, reason);
        journal.Add(walletId, AccountCategory.CustomerWalletLiability, LedgerDirection.Debit, amount);
        journal.Add(walletId, AccountCategory.HeldFunds, LedgerDirection.Credit, amount);
        return journal;
    }

    public static JournalTransaction CreateHoldRelease(long walletId, decimal amount, string reason)
    {
        ValidateWalletAndAmount(walletId, amount);
        var journal = new JournalTransaction(JournalType.HoldRelease, reason);
        journal.Add(walletId, AccountCategory.HeldFunds, LedgerDirection.Debit, amount);
        journal.Add(walletId, AccountCategory.CustomerWalletLiability, LedgerDirection.Credit, amount);
        return journal;
    }

    public bool IsBalanced() =>
        _entries.Where(e => e.Direction == LedgerDirection.Debit).Sum(e => e.Amount) ==
        _entries.Where(e => e.Direction == LedgerDirection.Credit).Sum(e => e.Amount);

    private void Add(long? walletId, AccountCategory category, LedgerDirection direction, decimal amount) =>
        _entries.Add(new LedgerEntry(walletId, category, direction, amount));

    private static void ValidateWalletAndAmount(long walletId, decimal amount)
    {
        if (walletId <= 0) throw new ArgumentOutOfRangeException(nameof(walletId));
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (decimal.Round(amount, 2, MidpointRounding.AwayFromZero) != amount)
            throw new ArgumentException("Amount must have at most two decimal places.", nameof(amount));
    }
}
