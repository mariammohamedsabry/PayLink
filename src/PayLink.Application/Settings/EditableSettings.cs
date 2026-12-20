using System.Globalization;

namespace PayLink.Application.Settings;

public enum SettingRule
{
    PositiveAmount,     // more than 0 (limits, payment range, a threshold)
    NonNegativeAmount,  // 0 or more (a fee)
    Rate                // between 0 and 1 (a percentage written as a fraction, so 1.5% is 0.015)
}

public sealed record SettingDefinition(string Key, string Description, string Default, SettingRule Rule)
{
    // Returns the number if the text is valid for this setting, otherwise null.
    public decimal? Parse(string text)
    {
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
            return null;

        var valid = Rule switch
        {
            SettingRule.PositiveAmount => number > 0m,
            SettingRule.NonNegativeAmount => number >= 0m,
            SettingRule.Rate => number is >= 0m and <= 1m,
            _ => false
        };
        return valid ? number : null;
    }

    public string RuleText => Rule switch
    {
        SettingRule.PositiveAmount => "a number greater than 0",
        SettingRule.NonNegativeAmount => "a number that is 0 or more",
        _ => "a fraction between 0 and 1 (1.5% is 0.015)"
    };
}

// The fee and limit values an administrator may change at run time (FR-24). Everything else (secrets, connection
// strings, the biller timeout) is deliberately not here: changing it needs a deployment.
public static class EditableSettings
{
    public const string MinimumPayment = "Payments:MinimumPayment";
    public const string MaximumPayment = "Payments:MaximumPayment";
    public const string DailyBasic = "Limits:DailyBasic";
    public const string DailyVerified = "Limits:DailyVerified";

    public static IReadOnlyList<SettingDefinition> All { get; } =
    [
        new(MinimumPayment, "Smallest single payment (EGP)", "5", SettingRule.PositiveAmount),
        new(MaximumPayment, "Largest single payment (EGP)", "10000", SettingRule.PositiveAmount),
        new(DailyBasic, "Daily payment limit of a basic account (EGP)", "5000", SettingRule.PositiveAmount),
        new(DailyVerified, "Daily payment limit of a verified account (EGP)", "30000", SettingRule.PositiveAmount),
        new("Payments:AgentCommissionRate", "Share of the service fee paid to an agent (0.40 is 40%)", "0.40", SettingRule.Rate),
        new("Fees:ElectroCo:Fixed", "ElectroCo service fee (EGP)", "2.50", SettingRule.NonNegativeAmount),
        new("Fees:AquaCo:Fixed", "AquaCo service fee (EGP)", "2.50", SettingRule.NonNegativeAmount),
        new("Fees:TopUpNet:Rate", "TopUpNet fee as a fraction of the amount (0.015 is 1.5%)", "0.015", SettingRule.Rate),
        new("Fees:TopUpNet:Minimum", "TopUpNet minimum fee (EGP)", "1", SettingRule.NonNegativeAmount),
        new("Fees:NetCo:Threshold", "NetCo amount up to which the lower fee applies (EGP)", "200", SettingRule.PositiveAmount),
        new("Fees:NetCo:Low", "NetCo fee up to the threshold (EGP)", "2", SettingRule.NonNegativeAmount),
        new("Fees:NetCo:High", "NetCo fee above the threshold (EGP)", "4", SettingRule.NonNegativeAmount)
    ];

    public static SettingDefinition? Find(string key) =>
        All.FirstOrDefault(definition => string.Equals(definition.Key, key, StringComparison.Ordinal));
}
