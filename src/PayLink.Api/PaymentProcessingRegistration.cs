using System.Globalization;
using PayLink.Application.Accounts;
using PayLink.Application.Abstractions;
using PayLink.Application.Fees;
using PayLink.Application.Fraud;
using PayLink.Application.Notifications;
using PayLink.Application.Payments;
using PayLink.Application.Reconciliation;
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
            BillerTimeout = TimeSpan.FromSeconds((double)Decimal(configuration, "Payments:BillerTimeoutSeconds")),
            AgentCommissionRate = Decimal(configuration, "Payments:AgentCommissionRate")
        });

        services.AddSingleton(TimeProvider.System);

        // Fraud checks: a chain of rules (blocked account, daily limit, velocity).
        services.AddSingleton(new FraudOptions
        {
            MaxPaymentsInWindow = (int)Decimal(configuration, "Fraud:MaxPaymentsInWindow"),
            Window = TimeSpan.FromSeconds((double)Decimal(configuration, "Fraud:WindowSeconds")),
            BlockDuration = TimeSpan.FromMinutes((double)Decimal(configuration, "Fraud:BlockMinutes"))
        });
        services.AddScoped<IFraudCheck>(sp => new FraudChain(
            sp.GetRequiredService<IFraudDataSource>(), sp.GetRequiredService<FraudOptions>(), sp.GetRequiredService<TimeProvider>()));

        // Notifications: an observer queues the messages, a background worker delivers them and retries failures.
        services.AddSingleton(new NotificationOptions
        {
            RetryDelays = (configuration["Notifications:RetryDelaysSeconds"] ?? "10,30,120")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(seconds => TimeSpan.FromSeconds(double.Parse(seconds, CultureInfo.InvariantCulture)))
                .ToArray(),
            PollInterval = TimeSpan.FromSeconds((double)Decimal(configuration, "Notifications:PollSeconds"))
        });
        services.AddScoped<IPaymentObserver, PaymentNotificationObserver>();
        services.AddScoped<NotificationDeliveryService>();
        services.AddScoped<NotificationQueryService>();
        services.AddHostedService<NotificationWorker>();

        // Unknown payments are asked about again (1, 5, 15 minutes); reconciliation compares our payments with settlement files.
        services.AddScoped<UnknownPaymentRetryService>();
        services.AddHostedService<UnknownPaymentWorker>();
        services.AddScoped<ReconciliationService>();
        services.AddScoped<ReconciliationQueryService>();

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
