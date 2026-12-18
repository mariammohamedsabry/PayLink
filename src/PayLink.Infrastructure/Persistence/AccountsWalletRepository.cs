using Microsoft.EntityFrameworkCore;
using PayLink.Application.Abstractions;
using PayLink.Domain.Accounts;
using PayLink.Domain.Wallet;

namespace PayLink.Infrastructure.Persistence;

public sealed class AccountsWalletRepository(PayLinkDbContext dbContext) : IAccountsWalletRepository
{
    public Task<bool> PhoneNumberExistsAsync(string phoneNumber, CancellationToken cancellationToken) =>
        dbContext.Users.AnyAsync(user => user.PhoneNumber == phoneNumber, cancellationToken);

    public async Task<(long UserId, long WalletId)> AddCustomerAsync(
        User user,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync(cancellationToken);

        var profile = new CustomerProfile(user.UserId);
        var wallet = new Wallet(user.UserId);

        dbContext.CustomerProfiles.Add(profile);
        dbContext.Wallets.Add(wallet);
        await dbContext.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return (user.UserId, wallet.WalletId);
    }

    public Task<User?> GetUserByIdAsync(long userId, CancellationToken cancellationToken) =>
        dbContext.Users.SingleOrDefaultAsync(user => user.UserId == userId, cancellationToken);

    public Task<Wallet?> GetWalletByOwnerAsync(long ownerUserId, CancellationToken cancellationToken) =>
        dbContext.Wallets.SingleOrDefaultAsync(wallet => wallet.OwnerUserId == ownerUserId, cancellationToken);

    public async Task<IReadOnlyList<LedgerEntry>> GetLedgerEntriesAsync(
        long walletId,
        CancellationToken cancellationToken)
    {
        return await dbContext.LedgerEntries
            .AsNoTracking()
            .Where(entry => entry.WalletId == walletId)
            .OrderBy(entry => entry.LedgerEntryId)
            .ToListAsync(cancellationToken);
    }

    public async Task<long> AddTopUpAndJournalAsync(
        TopUp topUp,
        JournalTransaction journal,
        CancellationToken cancellationToken)
    {
        if (!journal.IsBalanced())
            throw new InvalidOperationException("An unbalanced journal cannot be persisted.");

        if (journal.Type != JournalType.TopUp)
            throw new InvalidOperationException("A top-up operation must use a TopUp journal.");

        if (topUp.Status != TopUpStatus.Accepted)
            throw new InvalidOperationException("Only accepted top-ups can be posted.");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        // Persist the journal first to obtain its database-generated ID.
        // Both saves remain inside the same transaction, so neither can commit alone.
        dbContext.JournalTransactions.Add(journal);
        await dbContext.SaveChangesAsync(cancellationToken);

        topUp.LinkToJournal(journal.JournalTransactionId);
        dbContext.TopUps.Add(topUp);
        await dbContext.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return topUp.TopUpId;
    }
}
