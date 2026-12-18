namespace PayLink.Domain.Wallet;

public class TopUp
{
    private TopUp() { } // For Entity Framework Core.

    public TopUp(long walletId, decimal amount, TopUpMethod method, long? agentUserId = null)
    {
        if (walletId <= 0) throw new ArgumentOutOfRangeException(nameof(walletId));
        if (amount <= 0 || decimal.Round(amount, 2, MidpointRounding.AwayFromZero) != amount)
            throw new ArgumentOutOfRangeException(nameof(amount), "Top-up amount must be positive and have at most two decimal places.");
        if (method == TopUpMethod.AgentCash && agentUserId is null)
            throw new ArgumentException("Agent cash top-up requires an agent.", nameof(agentUserId));

        WalletId = walletId;
        Amount = amount;
        Method = method;
        AgentUserId = agentUserId;
        Status = TopUpStatus.Declined; // Must be explicitly accepted before posting a journal.
        RequestedAt = DateTime.UtcNow;
    }

    public long TopUpId { get; private set; }
    public long WalletId { get; private set; }
    public long? AgentUserId { get; private set; }
    public long JournalTransactionId { get; private set; }
    public decimal Amount { get; private set; }
    public TopUpMethod Method { get; private set; }
    public TopUpStatus Status { get; private set; }
    public DateTime RequestedAt { get; private set; }

    public void LinkToJournal(long journalTransactionId)
    {
        if (journalTransactionId <= 0)
            throw new ArgumentOutOfRangeException(nameof(journalTransactionId));
        if (JournalTransactionId != 0)
            throw new InvalidOperationException("A top-up can only be linked to one journal transaction.");

        JournalTransactionId = journalTransactionId;
    }

    public void Accept() => Status = TopUpStatus.Accepted;
    public void Decline() => Status = TopUpStatus.Declined;
}
