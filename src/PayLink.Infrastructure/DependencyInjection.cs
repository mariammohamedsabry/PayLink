using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PayLink.Application.Abstractions;
using PayLink.Application.BillerCatalog;
using PayLink.Domain.Notifications;
using PayLink.Infrastructure.Notifications;
using PayLink.Infrastructure.Persistence;
using PayLink.Infrastructure.Security;

namespace PayLink.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<PayLinkDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<IAccountsWalletRepository, AccountsWalletRepository>();
        services.AddScoped<IBillerCatalogRepository, BillerCatalogRepository>();
        services.AddScoped<BillerCatalogService>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IPaymentLedger, PaymentLedger>();
        services.AddScoped<ICustomerProfileRepository, CustomerProfileRepository>();
        services.AddScoped<IFraudDataSource, FraudDataSource>();
        services.AddScoped<IAgentDirectory, AgentDirectory>();
        services.AddScoped<INotificationStore, NotificationStore>();
        services.AddScoped<IReconciliationStore, ReconciliationStore>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();

        // Simulated notification providers (SMS, push, email); the demo can switch one of them "down".
        services.AddSingleton<SimulatedProviders>();
        foreach (var channel in new[] { NotificationChannel.Sms, NotificationChannel.Push, NotificationChannel.Email })
        {
            services.AddSingleton<INotificationSender>(sp => new SimulatedNotificationSender(
                channel, sp.GetRequiredService<SimulatedProviders>(), sp.GetRequiredService<ILogger<SimulatedNotificationSender>>()));
        }

        return services;
    }
}
