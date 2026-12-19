using System.Globalization;
using PayLink.Application.Accounts;
using PayLink.Application.Fees;
using PayLink.Application.Payments;
using PayLink.Application.Wallet;
using PayLink.Domain.Fees;

namespace PayLink.Api;

public static class PaymentProcessingRegistration
{
    // Business rules (section 2.6 of the brief) come from configuration, not from code.
    public static IServiceCollection AddPaymentProcessing(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(new PaymentOptions
        {
            MinimumPayment = Decimal(configuration, "Payments:MinimumPayment"),
            MaximumPayment = Decimal(configuration, "Payments:MaximumPayment"),
            BillerTimeout = TimeSpan.FromSeconds((double)Decimal(configuration, "Payments:BillerTimeoutSeconds"))
        });

        services.AddSingleton<IFeeCalculator>(_ => new FeeCalculator(
            new Dictionary<string, IFeeStrategy>
            {
                ["ELECTROCO"] = new FixedFee(Decimal(configuration, "Fees:ElectroCo:Fixed")),
                ["AQUACO"] = new FixedFee(Decimal(configuration, "Fees:AquaCo:Fixed")),
                ["TOPUPNET"] = new PercentageFee(Decimal(configuration, "Fees:TopUpNet:Rate"), Decimal(configuration, "Fees:TopUpNet:Minimum")),
                ["NETCO"] = new TieredFee(
                    Decimal(configuration, "Fees:NetCo:Threshold"), Decimal(configuration, "Fees:NetCo:Low"), Decimal(configuration, "Fees:NetCo:High"))
            },
            Promotion(configuration)));

        services.AddScoped<PaymentService>();
        services.AddScoped<CustomerPaymentService>();
        services.AddScoped<CustomerRegistrationService>();
        services.AddScoped<CustomerProfileService>();
        services.AddScoped<WalletQueryService>();
        services.AddScoped<WalletTopUpService>();
        return services;
    }

    private static PromotionPeriod? Promotion(IConfiguration configuration)
    {
        var biller = configuration["Fees:Promotion:BillerCode"];
        var start = configuration["Fees:Promotion:StartUtc"];
        var end = configuration["Fees:Promotion:EndUtc"];
        if (string.IsNullOrWhiteSpace(biller) || string.IsNullOrWhiteSpace(start) || string.IsNullOrWhiteSpace(end)) return null;

        return new PromotionPeriod(biller,
            DateTime.Parse(start, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
            DateTime.Parse(end, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal));
    }

    private static decimal Decimal(IConfiguration configuration, string key) =>
        decimal.Parse(
            configuration[key] ?? throw new InvalidOperationException($"Configuration value '{key}' is missing."),
            NumberStyles.Number, CultureInfo.InvariantCulture);
}
