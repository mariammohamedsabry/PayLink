using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Application.Accounts;
using PayLink.Application.Abstractions;
using PayLink.Application.Fees;
using PayLink.Application.Fraud;
using PayLink.Application.Messaging;
using PayLink.Application.Notifications;
using PayLink.Application.Payments;
using PayLink.Application.Reconciliation;
using PayLink.Application.Settings;
using PayLink.Application.Wallet;
using PayLink.Infrastructure.Persistence;

namespace PayLink.Infrastructure;

public static class PaymentProcessingRegistration
{
    // Business rules (section 2.6 of the brief) come from configuration, not from code. The fee and limit values an
    // administrator may edit (FR-24) are read through SettingsCache: appsettings.json plus the changes stored in the database.
    // Their option objects are scoped, so every request builds them from the current values.
    public static IServiceCollection AddPaymentProcessing(this IServiceCollection services, Func<string, string?> setting)
    {
        services.AddSingleton(new SettingsCache(setting));
        services.AddScoped(sp => RuntimeSettings.BuildPaymentOptions(sp.GetRequiredService<SettingsCache>().Get));
        services.AddScoped<SettingsService>();

        services.AddSingleton(TimeProvider.System);

        // Fraud checks: a chain of rules (blocked account, daily limit, velocity).
        services.AddScoped(sp => RuntimeSettings.BuildFraudOptions(sp.GetRequiredService<SettingsCache>().Get));
        services.AddScoped<IFraudCheck>(sp => new FraudChain(
            sp.GetRequiredService<IFraudDataSource>(), sp.GetRequiredService<FraudOptions>(), sp.GetRequiredService<TimeProvider>()));

        // Notifications and reconciliation are event-driven: the observer writes the outcome of a payment to the outbox, the relay
        // (in the API) sends it to RabbitMQ, and the worker service consumes it: it queues the messages, delivers them and retries failures.
        services.AddSingleton(new NotificationOptions
        {
            RetryDelays = (setting("Notifications:RetryDelaysSeconds") ?? "10,30,120")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(seconds => TimeSpan.FromSeconds(double.Parse(seconds, CultureInfo.InvariantCulture)))
                .ToArray(),
            PollInterval = TimeSpan.FromSeconds((double)Decimal(setting, "Notifications:PollSeconds"))
        });
        services.AddScoped<IPaymentObserver, PaymentEventObserver>();
        services.AddScoped<OutboxRelayService>();
        services.AddScoped<PaymentNotificationObserver>();
        services.AddScoped<PaymentOutcomeHandler>();
        services.AddScoped<ReconciliationRequestHandler>();
        services.AddScoped<NotificationDeliveryService>();
        services.AddScoped<NotificationQueryService>();

        // Unknown payments are asked about again (1, 5, 15 minutes, by the API's UnknownPaymentWorker); reconciliation compares our payments with settlement files.
        services.AddScoped<UnknownPaymentRetryService>();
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

    private static decimal Decimal(Func<string, string?> setting, string key) =>
        decimal.Parse(
            setting(key) ?? throw new InvalidOperationException($"Configuration value '{key}' is missing."),
            NumberStyles.Number, CultureInfo.InvariantCulture);
}
