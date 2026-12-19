namespace PayLink.Application.Abstractions;

// Money operations needed by Payment Processing. Every method writes ledger entries; balances are never overwritten.
public interface IPaymentLedger
{
    Task<long?> GetWalletIdAsync(long customerUserId, CancellationToken cancellationToken);

    // Must check the available balance and move the money in ONE atomic step (hard case 4: the balance never goes negative).
    Task<bool> TryHoldFundsAsync(long walletId, long paymentId, decimal amount, CancellationToken cancellationToken);

    // Turns the hold into a final charge: the biller is owed billAmount, PayLink earns feeAmount,
    // and the agent (if any) is paid commissionAmount out of that fee. Everything is posted in one transaction.
    Task FinaliseHoldAsync(long paymentId, decimal billAmount, decimal feeAmount,
        long? agentWalletId, decimal commissionAmount, CancellationToken cancellationToken);

    Task ReleaseHoldAsync(long paymentId, CancellationToken cancellationToken);
}
