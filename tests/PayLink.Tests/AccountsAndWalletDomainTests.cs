using PayLink.Domain.Accounts;
using PayLink.Domain.Wallet;

namespace PayLink.Tests;

public class AccountsAndWalletDomainTests
{
    [Fact]
    public void NewCustomerProfile_UsesBasicVerificationAndBasicLimit()
    {
        var profile = new CustomerProfile(10);

        Assert.Equal(VerificationLevel.Basic, profile.VerificationLevel);
        Assert.Equal(AccountStatus.Active, profile.Status);
        Assert.Equal(5000m, profile.DailyPaymentLimit);
    }

    [Fact]
    public void UpgradeToVerified_RaisesDailyLimit()
    {
        var profile = new CustomerProfile(10);

        profile.UpgradeToVerified();

        Assert.Equal(VerificationLevel.Verified, profile.VerificationLevel);
        Assert.Equal(30000m, profile.DailyPaymentLimit);
    }

    [Fact]
    public void BlockAndUnblock_ChangeAccountStatus()
    {
        var profile = new CustomerProfile(10);
        var blockedUntil = DateTime.UtcNow.AddMinutes(10);

        profile.Block(blockedUntil);
        Assert.Equal(AccountStatus.Blocked, profile.Status);
        Assert.Equal(blockedUntil, profile.BlockedUntil);

        profile.Unblock();
        Assert.Equal(AccountStatus.Active, profile.Status);
        Assert.Null(profile.BlockedUntil);
    }

    [Fact]
    public void TopUpJournal_CreatesBalancedDebitAndCreditEntries()
    {
        var journal = JournalTransaction.CreateTopUp(25, 100m);

        Assert.True(journal.IsBalanced());
        Assert.Equal(2, journal.Entries.Count);
        Assert.Contains(journal.Entries, entry => entry.AccountCategory == AccountCategory.FundingTopUpClearing && entry.Direction == LedgerDirection.Debit && entry.WalletId is null);
        Assert.Contains(journal.Entries, entry => entry.AccountCategory == AccountCategory.CustomerWalletLiability && entry.Direction == LedgerDirection.Credit && entry.WalletId == 25);
    }

    [Fact]
    public void HoldJournal_MovesFundsFromAvailableToHeldAndIsBalanced()
    {
        var journal = JournalTransaction.CreateHold(25, 40m, "Payment hold");

        Assert.True(journal.IsBalanced());
        Assert.Contains(journal.Entries, entry => entry.AccountCategory == AccountCategory.CustomerWalletLiability && entry.Direction == LedgerDirection.Debit);
        Assert.Contains(journal.Entries, entry => entry.AccountCategory == AccountCategory.HeldFunds && entry.Direction == LedgerDirection.Credit);
    }

    [Fact]
    public void HoldReleaseJournal_ReturnsFundsToAvailableAndIsBalanced()
    {
        var journal = JournalTransaction.CreateHoldRelease(25, 40m, "Failed payment release");

        Assert.True(journal.IsBalanced());
        Assert.Contains(journal.Entries, entry => entry.AccountCategory == AccountCategory.HeldFunds && entry.Direction == LedgerDirection.Debit);
        Assert.Contains(journal.Entries, entry => entry.AccountCategory == AccountCategory.CustomerWalletLiability && entry.Direction == LedgerDirection.Credit);
    }

    [Fact]
    public void Hold_CannotBeReleasedTwice()
    {
        var hold = new Hold(25, 100, 40m);
        hold.Release();

        Assert.Throws<InvalidOperationException>(() => hold.Release());
    }

    [Fact]
    public void AgentCashTopUp_RequiresAgentId()
    {
        Assert.Throws<ArgumentException>(() => new TopUp(25, 100m, TopUpMethod.AgentCash));
    }
}
