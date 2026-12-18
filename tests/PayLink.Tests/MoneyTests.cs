using PayLink.Domain.Common;

namespace PayLink.Tests;

public class MoneyTests
{
    [Fact]
    public void Round_MidpointGoesAwayFromZero()
    {
        Assert.Equal(0.05m, Money.Round(0.045m));
    }
}
