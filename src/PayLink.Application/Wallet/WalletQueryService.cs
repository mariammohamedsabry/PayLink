using PayLink.Application.Abstractions;

namespace PayLink.Application.Wallet;

public sealed class WalletQueryService(IAccountsWalletRepository repository)
{
    public async Task<WalletBalanceResult> GetBalanceAsync(
        long ownerUserId,
        CancellationToken cancellationToken = default)
    {
        if (ownerUserId <= 0)
            throw new ArgumentOutOfRangeException(nameof(ownerUserId));

        var wallet = await repository.GetWalletByOwnerAsync(ownerUserId, cancellationToken)
            ?? throw new KeyNotFoundException("Wallet was not found.");

        var entries = await repository.GetLedgerEntriesAsync(wallet.WalletId, cancellationToken);

        return new WalletBalanceResult(
            wallet.WalletId,
            wallet.Currency,
            wallet.GetAvailableBalance(entries),
            wallet.GetHeldBalance(entries));
    }

    public async Task<IReadOnlyList<WalletLedgerEntryResult>> GetHistoryAsync(
        long ownerUserId,
        CancellationToken cancellationToken = default)
    {
        if (ownerUserId <= 0)
            throw new ArgumentOutOfRangeException(nameof(ownerUserId));

        var wallet = await repository.GetWalletByOwnerAsync(ownerUserId, cancellationToken)
            ?? throw new KeyNotFoundException("Wallet was not found.");

        var entries = await repository.GetLedgerEntriesAsync(wallet.WalletId, cancellationToken);

        return entries
            .OrderByDescending(entry => entry.JournalTransactionId)
            .ThenBy(entry => entry.LedgerEntryId)
            .Select(entry => new WalletLedgerEntryResult(
                entry.JournalTransactionId,
                entry.WalletId,
                entry.AccountCategory,
                entry.Direction,
                entry.Amount))
            .ToArray();
    }
}
