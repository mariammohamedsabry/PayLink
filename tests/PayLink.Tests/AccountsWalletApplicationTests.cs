using PayLink.Application.Abstractions;
using PayLink.Application.Accounts;
using PayLink.Application.Wallet;
using PayLink.Domain.Accounts;
using PayLink.Domain.Wallet;

namespace PayLink.Tests;

public sealed class AccountsWalletApplicationTests
{
    [Fact]
    public async Task RegisterAsync_CreatesCustomerWithBasicProfileAndWallet()
    {
        var repository = new FakeAccountsWalletRepository();
        var service = new CustomerRegistrationService(repository, new FakePasswordHasher());

        var result = await service.RegisterAsync(
            new RegistrationRequest(" Sara Ali ", "01000000000", "password123", null));

        Assert.Equal(1, result.UserId);
        Assert.Equal(1, result.WalletId);
        Assert.Equal("EGP", result.Currency);
        Assert.Equal(UserRole.Customer, repository.AddedUser!.Role);
        Assert.Equal(VerificationLevel.Basic, repository.AddedProfile!.VerificationLevel);
    }

    [Fact]
    public async Task RegisterAsync_RejectsDuplicatePhoneNumber()
    {
        var repository = new FakeAccountsWalletRepository { PhoneExists = true };
        var service = new CustomerRegistrationService(repository, new FakePasswordHasher());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RegisterAsync(new RegistrationRequest("Sara", "01000000000", "password123", null)));
    }

    [Fact]
    public async Task RegisterAsync_RejectsShortPassword()
    {
        var service = new CustomerRegistrationService(new FakeAccountsWalletRepository(), new FakePasswordHasher());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.RegisterAsync(new RegistrationRequest("Sara", "01000000000", "short", null)));
    }

    [Fact]
    public async Task GetBalanceAsync_ComputesBalancesFromLedgerEntries()
    {
        var repository = new FakeAccountsWalletRepository();
        repository.SeedWallet(1, 1);
        repository.SeedJournal(JournalTransaction.CreateTopUp(1, 100m));
        repository.SeedJournal(JournalTransaction.CreateHold(1, 30m, "Test hold"));

        var service = new WalletQueryService(repository);
        var result = await service.GetBalanceAsync(1);

        Assert.Equal(70m, result.AvailableBalance);
        Assert.Equal(30m, result.HeldBalance);
    }

    [Fact]
    public async Task TopUpAsync_RejectsAgentCashWithoutAgent()
    {
        var repository = new FakeAccountsWalletRepository();
        repository.SeedWallet(1, 1);
        var service = new WalletTopUpService(repository);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TopUpAsync(new TopUpRequest(1, 50m, TopUpMethod.AgentCash)));
    }

    private sealed class FakePasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => $"hashed:{password}";
    }

    private sealed class FakeAccountsWalletRepository : IAccountsWalletRepository
    {
        private readonly List<LedgerEntry> _entries = [];
        private long _nextUserId = 1;
        private long _nextWalletId = 1;

        public bool PhoneExists { get; set; }
        public User? AddedUser { get; private set; }
        public CustomerProfile? AddedProfile { get; private set; }
        private global::PayLink.Domain.Wallet.Wallet? _wallet;

        public Task<bool> PhoneNumberExistsAsync(string phoneNumber, CancellationToken cancellationToken) =>
            Task.FromResult(PhoneExists);

        public Task<(long UserId, long WalletId)> AddCustomerAsync(User user, CancellationToken cancellationToken)
        {
            AddedUser = user;
            var userId = _nextUserId++;
            SetPrivateId(user, "UserId", userId);
            AddedProfile = new CustomerProfile(userId);
            _wallet = new global::PayLink.Domain.Wallet.Wallet(userId);
            var walletId = _nextWalletId++;
            SetPrivateId(_wallet, "WalletId", walletId);
            return Task.FromResult((userId, walletId));
        }

        public Task<User?> GetUserByIdAsync(long userId, CancellationToken cancellationToken) =>
            Task.FromResult<User?>(null);

        public Task<global::PayLink.Domain.Wallet.Wallet?> GetWalletByOwnerAsync(long ownerUserId, CancellationToken cancellationToken) =>
            Task.FromResult(_wallet is not null && _wallet.OwnerUserId == ownerUserId ? _wallet : null);

        public Task<IReadOnlyList<LedgerEntry>> GetLedgerEntriesAsync(long walletId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<LedgerEntry>>(_entries.Where(entry => entry.WalletId == walletId).ToArray());

        public Task<long> AddTopUpAndJournalAsync(TopUp topUp, JournalTransaction journal, CancellationToken cancellationToken)
        {
            _entries.AddRange(journal.Entries);
            return Task.FromResult(1L);
        }

        public void SeedWallet(long walletId, long ownerUserId)
        {
            _wallet = new global::PayLink.Domain.Wallet.Wallet(ownerUserId);
            SetPrivateId(_wallet, "WalletId", walletId);
        }

        public void SeedJournal(JournalTransaction journal)
        {
            var journalId = _entries.Count + 1;
            SetPrivateId(journal, "JournalTransactionId", journalId);
            foreach (var entry in journal.Entries)
            {
                SetPrivateId(entry, "JournalTransactionId", journalId);
                _entries.Add(entry);
            }
        }

        private static void SetPrivateId<T>(T target, string propertyName, long value)
        {
            var property = typeof(T).GetProperty(propertyName)!;
            property.SetValue(target, value);
        }
    }
}
