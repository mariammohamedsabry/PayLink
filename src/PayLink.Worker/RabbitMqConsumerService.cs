using System.Text;
using PayLink.Infrastructure.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace PayLink.Worker;

public delegate Task MessageHandler(IServiceProvider services, string routingKey, string body, CancellationToken cancellationToken);

// Reads one queue. Each message is handled in its own scope (its own DbContext) and acknowledged only after the handler
// finished, so a crash in the middle means the broker delivers it again (at-least-once). A message that still fails after
// 3 attempts is moved to the dead-letter queue instead of blocking the queue.
public sealed class RabbitMqConsumerService(
    RabbitMqOptions options,
    string queue,
    MessageHandler handle,
    IServiceScopeFactory scopeFactory,
    SchemaReadyGate gate,
    ILogger logger) : BackgroundService
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await gate.WaitAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            IConnection? connection = null;
            IChannel? channel = null;
            try
            {
                connection = await RabbitMqConnection.OpenAsync(options, stoppingToken);
                channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                await RabbitMqTopology.DeclareAsync(channel, options.Exchange, stoppingToken);
                await channel.BasicQosAsync(0, 10, false, stoppingToken);

                var consuming = channel;
                var consumer = new AsyncEventingBasicConsumer(consuming);
                consumer.ReceivedAsync += (_, delivery) => OnReceivedAsync(consuming, delivery, stoppingToken);
                await channel.BasicConsumeAsync(queue, false, consumer, stoppingToken);

                logger.LogInformation("Consuming the queue {Queue}", queue);
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Cannot consume the queue {Queue} yet; trying again in {Seconds} seconds", queue, ReconnectDelay.TotalSeconds);
                try { await Task.Delay(ReconnectDelay, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
            finally
            {
                try { channel?.Dispose(); } catch { /* already closed */ }
                try { connection?.Dispose(); } catch { /* already closed */ }
            }
        }
    }

    private async Task OnReceivedAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken cancellationToken)
    {
        var body = Encoding.UTF8.GetString(delivery.Body.Span);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await handle(scope.ServiceProvider, delivery.RoutingKey, body, cancellationToken);
                await channel.BasicAckAsync(delivery.DeliveryTag, false, cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return; // stopping: the message stays unacknowledged, so the broker delivers it again later
            }
            catch (Exception ex) when (attempt < MaxAttempts)
            {
                logger.LogWarning(ex, "Handling '{RoutingKey}' failed (attempt {Attempt} of {Max}); trying again", delivery.RoutingKey, attempt, MaxAttempts);
                try { await Task.Delay(RetryDelay, cancellationToken); }
                catch (OperationCanceledException) { return; }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Handling '{RoutingKey}' failed {Max} times; moving the message to the dead-letter queue", delivery.RoutingKey, MaxAttempts);
                try { await channel.BasicNackAsync(delivery.DeliveryTag, false, false, cancellationToken); }
                catch (Exception nackError) { logger.LogError(nackError, "The message could not be rejected either"); }
                return;
            }
        }
    }
}
