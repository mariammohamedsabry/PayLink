using System.Globalization;
using PayLink.Application.Fees;
using PayLink.Application.Fraud;
using PayLink.Application.Payments;
using PayLink.Domain.Fees;

namespace PayLink.Application.Settings;

// Builds the business-rule objects from a key lookup (configuration plus database overrides), so a new value is used
// by the next request (FR-24). The lookup is a function so this class does not depend on any configuration library.
public static class RuntimeSettings
{
    public static PaymentOptions BuildPaymentOptions(Func<string, string?> get) => new()
    {
        MinimumPayment = Required(get, "Payments:MinimumPayment"),
        MaximumPayment = Required(get, "Payments:MaximumPayment"),
        BillerTimeout = TimeSpan.FromSeconds((double)Required(get, "Payments:BillerTimeoutSeconds")),
        AgentCommissionRate = Required(get, "Payments:AgentCommissionRate")
    };

    public static FraudOptions BuildFraudOptions(Func<string, string?> get)
    {
        var defaults = new FraudOptions();
        return new FraudOptions
        {
            MaxPaymentsInWindow = (int)Required(get, "Fraud:MaxPaymentsInWindow"),
            Window = TimeSpan.FromSeconds((double)Required(get, "Fraud:WindowSeconds")),
            BlockDuration = TimeSpan.FromMinutes((double)Required(get, "Fraud:BlockMinutes")),
            DailyLimitBasic = Optional(get, EditableSettings.DailyBasic) ?? defaults.DailyLimitBasic,
            DailyLimitVerified = Optional(get, EditableSettings.DailyVerified) ?? defaults.DailyLimitVerified
        };
    }

    public static IFeeCalculator BuildFeeCalculator(Func<string, string?> get, TimeProvider? clock = null) =>
        new FeeCalculator(
            new Dictionary<string, IFeeStrategy>
            {
                ["ELECTROCO"] = new FixedFee(Required(get, "Fees:ElectroCo:Fixed")),
                ["AQUACO"] = new FixedFee(Required(get, "Fees:AquaCo:Fixed")),
                ["TOPUPNET"] = new PercentageFee(Required(get, "Fees:TopUpNet:Rate"), Required(get, "Fees:TopUpNet:Minimum")),
                ["NETCO"] = new TieredFee(Required(get, "Fees:NetCo:Threshold"), Required(get, "Fees:NetCo:Low"), Required(get, "Fees:NetCo:High"))
            },
            Promotion(get),
            clock);

    // Section 2.6: during a promotion period the fee is 0 for one chosen biller. All three values must be set to switch it on.
    private static PromotionPeriod? Promotion(Func<string, string?> get)
    {
        var biller = get("Fees:Promotion:BillerCode");
        var start = get("Fees:Promotion:StartUtc");
        var end = get("Fees:Promotion:EndUtc");
        if (string.IsNullOrWhiteSpace(biller) || string.IsNullOrWhiteSpace(start) || string.IsNullOrWhiteSpace(end)) return null;

        return new PromotionPeriod(biller, ParseUtc(start), ParseUtc(end));
    }

    private static DateTime ParseUtc(string text) =>
        DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    private static decimal Required(Func<string, string?> get, string key) =>
        Optional(get, key) ?? throw new InvalidOperationException($"Configuration value '{key}' is missing.");

    private static decimal? Optional(Func<string, string?> get, string key)
    {
        var text = get(key);
        return string.IsNullOrWhiteSpace(text) ? null : decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture);
    }
}
