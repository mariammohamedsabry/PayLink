using PayLink.Application.Messaging;
using RabbitMQ.Client;

namespace PayLink.Infrastructure.Messaging;

// The exchanges, queues and bindings of the system, declared in one place. Declaring is idempotent, so the API (producer) and
// the worker (consumer) both run it: an event sent before the worker has ever started still waits in its queue.
public static class RabbitMqTopology
{
    public const string DeadLetterExchange = "paylink.events.dead";
    public const string DeadLetterQueue = "paylink.dead-letter";
    public const string NotificationsQueue = "paylink.notifications";
    public const string ReconciliationQueue = "paylink.reconciliation";

    public static async Task DeclareAsync(IChannel channel, string exchange, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(exchange: exchange, type: ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);

        // A message a consumer cannot process (after its retries) is moved here instead of being lost or looping forever.
        await channel.ExchangeDeclareAsync(exchange: DeadLetterExchange, type: ExchangeType.Fanout, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(queue: DeadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(queue: DeadLetterQueue, exchange: DeadLetterExchange, routingKey: string.Empty, cancellationToken: cancellationToken);

        await DeclareQueueAsync(channel, exchange, NotificationsQueue,
            [EventRoutingKeys.PaymentCompleted, EventRoutingKeys.PaymentRefunded, EventRoutingKeys.ProviderOutageRequested], cancellationToken);
        await DeclareQueueAsync(channel, exchange, ReconciliationQueue,
            [EventRoutingKeys.ReconciliationRequested], cancellationToken);
    }

    private static async Task DeclareQueueAsync(IChannel channel, string exchange, string queue, string[] routingKeys, CancellationToken cancellationToken)
    {
        var arguments = new Dictionary<string, object?> { ["x-dead-letter-exchange"] = DeadLetterExchange };
        await channel.QueueDeclareAsync(queue: queue, durable: true, exclusive: false, autoDelete: false, arguments: arguments, cancellationToken: cancellationToken);

        foreach (var routingKey in routingKeys)
            await channel.QueueBindAsync(queue: queue, exchange: exchange, routingKey: routingKey, cancellationToken: cancellationToken);
    }
}
