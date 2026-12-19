using PayLink.Application.Fees;
using PayLink.Domain.Fees;

namespace PayLink.Tests;

public class FeeCalculatorTests
{
    private static readonly DateTime PromoStart = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime PromoEnd = new(2026, 12, 31, 23, 59, 59, DateTimeKind.Utc);

    private static FeeCalculator Create(PromotionPeriod? promotion = null, DateTime? now = null) => new(
        new Dictionary<string, IFeeStrategy>
        {
            ["ELECTROCO"] = new FixedFee(2.50m),
            ["AQUACO"] = new FixedFee(2.50m),
            ["TOPUPNET"] = new PercentageFee(0.015m, 1m),
            ["NETCO"] = new TieredFee(200m, 2m, 4m)
        },
        promotion,
        new FixedTimeProvider(new DateTimeOffset(now ?? new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc))));

    [Theory]
    [InlineData("ELECTROCO", 350, 2.50)]
    [InlineData("AQUACO", 80, 2.50)]
    public void ElectricityAndWater_HaveFixedFee(string biller, double amount, double expected) =>
        Assert.Equal((decimal)expected, Create().Calculate(biller, (decimal)amount));

    [Theory]
    [InlineData(100, 1.50)]
    [InlineData(20, 1.00)]
    [InlineData(1000, 15.00)]
    [InlineData(1001.50, 15.02)]
    public void MobileTopUp_IsOnePointFivePercentWithMinimumOfOne(double amount, double expected) =>
        Assert.Equal((decimal)expected, Create().Calculate("TOPUPNET", (decimal)amount));

    [Theory]
    [InlineData(200, 2)]
    [InlineData(200.01, 4)]
    [InlineData(50, 2)]
    public void Internet_IsTiered(double amount, double expected) =>
        Assert.Equal((decimal)expected, Create().Calculate("NETCO", (decimal)amount));

    [Fact]
    public void Promotion_MakesFeeZeroForChosenBillerDuringThePeriod()
    {
        var promotion = new PromotionPeriod("ELECTROCO", PromoStart, PromoEnd);
        var calculator = Create(promotion, new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc));

        Assert.Equal(0m, calculator.Calculate("ELECTROCO", 350m));
        Assert.Equal(2.50m, calculator.Calculate("AQUACO", 350m));
    }

    [Fact]
    public void Promotion_DoesNotApplyOutsideThePeriod()
    {
        var promotion = new PromotionPeriod("ELECTROCO", PromoStart, PromoEnd);

        Assert.Equal(2.50m, Create(promotion, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)).Calculate("ELECTROCO", 350m));
    }

    [Fact]
    public void UnknownBiller_Throws() =>
        Assert.Throws<KeyNotFoundException>(() => Create().Calculate("NOPE", 100m));
}
