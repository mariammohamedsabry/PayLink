using PayLink.Application.Settings;

namespace PayLink.Tests;

// FR-24: the objects that apply the business rules are built from the current values, so a change is used by the next payment.
public class RuntimeSettingsTests
{
    private static readonly Dictionary<string, string> Baseline = new()
    {
        ["Payments:MinimumPayment"] = "5",
        ["Payments:MaximumPayment"] = "10000",
        ["Payments:BillerTimeoutSeconds"] = "10",
        ["Payments:AgentCommissionRate"] = "0.40",
        ["Fraud:MaxPaymentsInWindow"] = "5",
        ["Fraud:WindowSeconds"] = "60",
        ["Fraud:BlockMinutes"] = "10",
        ["Fees:ElectroCo:Fixed"] = "2.50",
        ["Fees:AquaCo:Fixed"] = "2.50",
        ["Fees:TopUpNet:Rate"] = "0.015",
        ["Fees:TopUpNet:Minimum"] = "1",
        ["Fees:NetCo:Threshold"] = "200",
        ["Fees:NetCo:Low"] = "2",
        ["Fees:NetCo:High"] = "4",
        ["Fees:Promotion:BillerCode"] = "",
        ["Fees:Promotion:StartUtc"] = "",
        ["Fees:Promotion:EndUtc"] = ""
    };

    private static Func<string, string?> Lookup(params (string Key, string Value)[] overrides)
    {
        var values = new Dictionary<string, string>(Baseline);
        foreach (var (key, value) in overrides) values[key] = value;
        return key => values.GetValueOrDefault(key);
    }

    [Fact]
    public void PaymentOptions_ComeFromTheCurrentValues()
    {
        var options = RuntimeSettings.BuildPaymentOptions(Lookup(("Payments:MinimumPayment", "10")));

        Assert.Equal(10m, options.MinimumPayment);
        Assert.Equal(10000m, options.MaximumPayment);
        Assert.Equal(TimeSpan.FromSeconds(10), options.BillerTimeout);
        Assert.Equal(0.40m, options.AgentCommissionRate);
    }

    [Fact]
    public void FraudOptions_KeepTheBriefDailyLimitsUnlessTheyAreChanged()
    {
        var standard = RuntimeSettings.BuildFraudOptions(Lookup());
        var changed = RuntimeSettings.BuildFraudOptions(Lookup(("Limits:DailyBasic", "2000"), ("Limits:DailyVerified", "50000")));

        Assert.Equal(5000m, standard.DailyLimitBasic);
        Assert.Equal(30000m, standard.DailyLimitVerified);
        Assert.Equal(2000m, changed.DailyLimitBasic);
        Assert.Equal(50000m, changed.DailyLimitVerified);
        Assert.Equal(5, standard.MaxPaymentsInWindow);
        Assert.Equal(TimeSpan.FromMinutes(10), standard.BlockDuration);
    }

    [Fact]
    public void FeeCalculator_UsesTheCurrentFee_SoAChangeAffectsTheNextPayment()
    {
        var before = RuntimeSettings.BuildFeeCalculator(Lookup());
        var after = RuntimeSettings.BuildFeeCalculator(Lookup(("Fees:ElectroCo:Fixed", "3.00")));

        Assert.Equal(2.50m, before.Calculate("ELECTROCO", 350m));
        Assert.Equal(3.00m, after.Calculate("ELECTROCO", 350m));
    }

    [Fact]
    public void FeeCalculator_AppliesEachRuleOfSection26()
    {
        var calculator = RuntimeSettings.BuildFeeCalculator(Lookup());

        Assert.Equal(2.50m, calculator.Calculate("AQUACO", 50m));
        Assert.Equal(1.50m, calculator.Calculate("TOPUPNET", 100m));
        Assert.Equal(1m, calculator.Calculate("TOPUPNET", 10m));
        Assert.Equal(2m, calculator.Calculate("NETCO", 200m));
        Assert.Equal(4m, calculator.Calculate("NETCO", 201m));
    }

    [Fact]
    public void FeeCalculator_AppliesAConfiguredPromotion()
    {
        var get = Lookup(
            ("Fees:Promotion:BillerCode", "ELECTROCO"),
            ("Fees:Promotion:StartUtc", "2026-12-01T00:00:00Z"),
            ("Fees:Promotion:EndUtc", "2026-12-31T23:59:59Z"));

        var calculator = RuntimeSettings.BuildFeeCalculator(get, new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)));

        Assert.Equal(0m, calculator.Calculate("ELECTROCO", 350m));
        Assert.Equal(2.50m, calculator.Calculate("AQUACO", 350m));
    }

    [Fact]
    public void AMissingRequiredValue_IsReportedByName()
    {
        var get = Lookup();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            RuntimeSettings.BuildPaymentOptions(key => key == "Payments:MinimumPayment" ? null : get(key)));

        Assert.Contains("Payments:MinimumPayment", ex.Message);
    }
}
