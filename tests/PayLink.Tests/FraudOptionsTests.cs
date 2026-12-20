using PayLink.Application.Fraud;
using PayLink.Domain.Accounts;

namespace PayLink.Tests;

// The daily limit of an account comes from the options (FR-24), chosen by its verification level.
public class FraudOptionsTests
{
    [Fact]
    public void DailyLimitFor_UsesTheBriefLimitsByDefault()
    {
        var options = new FraudOptions();

        Assert.Equal(5000m, options.DailyLimitFor(VerificationLevel.Basic));
        Assert.Equal(30000m, options.DailyLimitFor(VerificationLevel.Verified));
    }

    [Fact]
    public void DailyLimitFor_FollowsTheEditedValues()
    {
        var options = new FraudOptions { DailyLimitBasic = 2000m, DailyLimitVerified = 50000m };

        Assert.Equal(2000m, options.DailyLimitFor(VerificationLevel.Basic));
        Assert.Equal(50000m, options.DailyLimitFor(VerificationLevel.Verified));
    }
}
