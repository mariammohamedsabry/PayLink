using PayLink.Application.Messaging;
using PayLink.Domain.Notifications;
using PayLink.Infrastructure.Notifications;

namespace PayLink.Worker;

// What each queue does with the events it receives. The logic lives in the Application layer; this only picks the handler.
public static class EventHandlers
{
    public static Task HandleNotificationEventAsync(IServiceProvider services, string routingKey, string body, CancellationToken cancellationToken)
    {
        switch (routingKey)
        {
            case EventRoutingKeys.PaymentCompleted:
            case EventRoutingKeys.PaymentRefunded:
                return services.GetRequiredService<PaymentOutcomeHandler>().HandleAsync(body, cancellationToken);

            // For the demo (hard case 5): the API asks, the service that delivers the messages switches its simulated provider.
            case EventRoutingKeys.ProviderOutageRequested:
                var request = EventJson.Deserialize<ProviderOutageRequested>(body);
                services.GetRequiredService<SimulatedProviders>()
                    .SetDown(Enum.Parse<NotificationChannel>(request.Channel, ignoreCase: true), request.Down);
                return Task.CompletedTask;

            default:
                throw new InvalidOperationException($"Unexpected routing key '{routingKey}' on the notifications queue.");
        }
    }

    public static Task HandleReconciliationEventAsync(IServiceProvider services, string routingKey, string body, CancellationToken cancellationToken) =>
        routingKey == EventRoutingKeys.ReconciliationRequested
            ? services.GetRequiredService<ReconciliationRequestHandler>().HandleAsync(body, cancellationToken)
            : throw new InvalidOperationException($"Unexpected routing key '{routingKey}' on the reconciliation queue.");
}
