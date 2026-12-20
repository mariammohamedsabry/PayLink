using System.Globalization;
using PayLink.Application.Accounts;
using PayLink.Application.Abstractions;
using PayLink.Application.Fees;
using PayLink.Application.Fraud;
using PayLink.Application.Notifications;
using PayLink.Application.Payments;
using PayLink.Application.Reconciliation;
using PayLink.Application.Settings;
using PayLink.Application.Wallet;
using PayLink.Infrastructure.Persistence;

namespace PayLink.Api;

public static class PaymentProcessingRegistration
{
    // Business rules (section 2.6 of the brief) come from configuration, not from code. The fee and limit values an
    // administrator may edit (FR-24) are read through SettingsCache: appsettings.json plus the changes stored in the database.
    // Their option objects are scoped, so every request builds them from the current values.
    public static IServiceCollection AddPaymentProcessing(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(new SettingsCache(key => configuration[key]));
        services.AddScoped(sp => RuntimeSettings.BuildPaymentOptions(sp.GetRequiredService<SettingsCache>().Get));
        services.AddScoped<SettingsService>();

        services.AddSingleton(TimeProvider.System);

        // Fraud checks: a chain of rules (blocked account, daily limit, velocity).
        services.AddScoped(sp => RuntimeSettings.BuildFraudOptions(sp.GetRequiredService<SettingsCache>().Get));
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

        services.AddScoped<IFeeCalculator>(sp =>
            RuntimeSettings.BuildFeeCalculator(sp.GetRequiredService<SettingsCache>().Get, sp.GetRequiredService<TimeProvider>()));

        services.AddScoped<PaymentService>();
        services.AddScoped<CustomerPaymentService>();
        services.AddScoped<CustomerRegistrationService>();
        services.AddScoped<CustomerProfileService>();
        services.AddScoped<WalletQueryService>();
        services.AddScoped<WalletTopUpService>();
        return services;
    }

    private static decimal Decimal(IConfiguration configuration, string key) =>
        decimal.Parse(
            configuration[key] ?? throw new InvalidOperationException($"Configuration value '{key}' is missing."),
            NumberStyles.Number, CultureInfo.InvariantCulture);
}
