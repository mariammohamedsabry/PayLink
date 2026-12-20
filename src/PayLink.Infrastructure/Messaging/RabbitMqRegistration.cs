using Microsoft.Extensions.DependencyInjection;
using PayLink.Application.Abstractions;

namespace PayLink.Infrastructure.Messaging;

public static class RabbitMqRegistration
{
    // Reads the broker settings through a lookup function, like AddBillerGateways does for the billers.
    public static IServiceCollection AddRabbitMq(this IServiceCollection services, Func<string, string?> setting)
    {
        services.AddSingleton(RabbitMqOptions.From(setting));
        services.AddSingleton<IMessagePublisher, RabbitMqPublisher>();
        return services;
    }
}
