using Microsoft.EntityFrameworkCore;
using PayLink.Application.Abstractions;
using PayLink.Domain.Wallet;

namespace PayLink.Infrastructure.Persistence;

// Money movements for payments. Each operation runs in one database transaction and first locks the wallet row,
// so two payments from the same wallet are handled one after the other and the balance can never go negative.
public sealed class PaymentLedger(PayLinkDbContext dbContext) : IPaymentLedger
{
    public Task<long?> GetWalletIdAsync(long customerUserId, CancellationToken cancellationToken) =>
        dbContext.Wallets
            .Where(wallet => wallet.OwnerUserId == customerUserId)
            .Select(wallet => (long?)wallet.WalletId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> TryHoldFundsAsync(long walletId, long paymentId, decimal amount, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await LockWalletAsync(walletId, cancellationToken);

        var available = await GetAvailableBalanceAsync(walletId, cancellationToken);
        if (available < amount)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        dbContext.Holds.Add(new Hold(walletId, paymentId, amount));
        dbContext.JournalTransactions.Add(JournalTransaction.CreateHold(walletId, amount, $"Hold for payment {paymentId}"));
        await dbContext.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task FinaliseHoldAsync(long paymentId, decimal billAmount, decimal feeAmount,
        long? agentWalletId, decimal commissionAmount, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var hold = await LockAndLoadHoldAsync(paymentId, cancellationToken);

        hold.Finalise(); // throws if the hold was already finalised or released
        dbContext.JournalTransactions.Add(
            JournalTransaction.CreatePaymentCompletion(hold.WalletId, billAmount, feeAmount, $"Payment {paymentId} completed"));

        // Same transaction: the agent's commission is credited together with the charge or not at all.
        if (agentWalletId is not null && commissionAmount > 0)
            dbContext.JournalTransactions.Add(
                JournalTransaction.CreateAgentCommission(agentWalletId.Value, commissionAmount, $"Commission for payment {paymentId}"));

        await dbContext.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ReleaseHoldAsync(long paymentId, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var hold = await LockAndLoadHoldAsync(paymentId, cancellationToken);

        hold.Release(); // throws if the hold was already finalised or released
        dbContext.JournalTransactions.Add(
            JournalTransaction.CreateHoldRelease(hold.WalletId, hold.Amount, $"Payment {paymentId} hold released"));
        await dbContext.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    // The lock is held until the surrounding transaction ends.
    private Task<int> LockWalletAsync(long walletId, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT wallet_id FROM wallets WITH (UPDLOCK, ROWLOCK) WHERE wallet_id = {walletId}",
            cancellationToken);

    private async Task<Hold> LockAndLoadHoldAsync(long paymentId, CancellationToken cancellationToken)
    {
        var walletId = await dbContext.Holds
            .AsNoTracking()
            .Where(hold => hold.PaymentId == paymentId)
            .Select(hold => hold.WalletId)
            .SingleAsync(cancellationToken);

        await LockWalletAsync(walletId, cancellationToken);

        // Loaded after the lock so a concurrent request cannot finalise or release the same hold twice.
        return await dbContext.Holds.SingleAsync(hold => hold.PaymentId == paymentId, cancellationToken);
    }

    private async Task<decimal> GetAvailableBalanceAsync(long walletId, CancellationToken cancellationToken)
    {
        var entries = dbContext.LedgerEntries
            .AsNoTracking()
            .Where(entry => entry.WalletId == walletId && entry.AccountCategory == AccountCategory.CustomerWalletLiability);

        var credits = await entries.Where(entry => entry.Direction == LedgerDirection.Credit).SumAsync(entry => entry.Amount, cancellationToken);
        var debits = await entries.Where(entry => entry.Direction == LedgerDirection.Debit).SumAsync(entry => entry.Amount, cancellationToken);
        return credits - debits;
    }
}
