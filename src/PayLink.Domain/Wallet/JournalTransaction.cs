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

    // Hold becomes a final charge: held funds are consumed, the biller is owed the bill amount, PayLink earns the fee.
    public static JournalTransaction CreatePaymentCompletion(long walletId, decimal billAmount, decimal feeAmount, string reason)
    {
        ValidateWalletAndAmount(walletId, billAmount);
        if (feeAmount < 0 || decimal.Round(feeAmount, 2, MidpointRounding.AwayFromZero) != feeAmount)
            throw new ArgumentException("Fee must be zero or positive with at most two decimal places.", nameof(feeAmount));
        var journal = new JournalTransaction(JournalType.PaymentCompletion, reason);
        journal.Add(walletId, AccountCategory.HeldFunds, LedgerDirection.Debit, billAmount + feeAmount);
        journal.Add(null, AccountCategory.BillerPayableClearing, LedgerDirection.Credit, billAmount);
        if (feeAmount > 0) journal.Add(null, AccountCategory.PayLinkFeeRevenue, LedgerDirection.Credit, feeAmount);
        return journal;
    }

    // The agent earns a share of PayLink's fee, credited to the agent's own wallet (FR-17).
    public static JournalTransaction CreateAgentCommission(long agentWalletId, decimal amount, string reason)
    {
        ValidateWalletAndAmount(agentWalletId, amount);
        var journal = new JournalTransaction(JournalType.Commission, reason);
        journal.Add(null, AccountCategory.PayLinkFeeRevenue, LedgerDirection.Debit, amount);
        journal.Add(agentWalletId, AccountCategory.CustomerWalletLiability, LedgerDirection.Credit, amount);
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
