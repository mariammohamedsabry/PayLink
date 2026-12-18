using PayLink.Domain.Accounts;
using PayLink.Domain.Wallet;

namespace PayLink.Application.Abstractions;

public interface IAccountsWalletRepository
{
    Task<bool> PhoneNumberExistsAsync(string phoneNumber, CancellationToken cancellationToken);
    Task<(long UserId, long WalletId)> AddCustomerAsync(User user, CancellationToken cancellationToken);
    Task<User?> GetUserByIdAsync(long userId, CancellationToken cancellationToken);
    Task<global::PayLink.Domain.Wallet.Wallet?> GetWalletByOwnerAsync(long ownerUserId, CancellationToken cancellationToken);
    Task<IReadOnlyList<LedgerEntry>> GetLedgerEntriesAsync(long walletId, CancellationToken cancellationToken);
    Task<long> AddTopUpAndJournalAsync(TopUp topUp, JournalTransaction journal, CancellationToken cancellationToken);
}
