namespace PayLink.Domain.Accounts;

public class CustomerProfile
{
    private CustomerProfile() { } // For Entity Framework Core.

    public CustomerProfile(long userId)
    {
        if (userId <= 0) throw new ArgumentOutOfRangeException(nameof(userId));
        UserId = userId;
        VerificationLevel = VerificationLevel.Basic;
        Status = AccountStatus.Active;
    }

    public long UserId { get; private set; }
    public VerificationLevel VerificationLevel { get; private set; }
    public AccountStatus Status { get; private set; }
    public DateTime? BlockedUntil { get; private set; }

    public decimal DailyPaymentLimit => VerificationLevel == VerificationLevel.Verified ? 30000m : 5000m;

    public void UpgradeToVerified() => VerificationLevel = VerificationLevel.Verified;

    public void Block(DateTime? until = null)
    {
        Status = AccountStatus.Blocked;
        BlockedUntil = until;
    }

    public void Unblock()
    {
        Status = AccountStatus.Active;
        BlockedUntil = null;
    }
}
