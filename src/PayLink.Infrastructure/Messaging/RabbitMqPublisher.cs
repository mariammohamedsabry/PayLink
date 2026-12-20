using System.Text;
using Microsoft.Extensions.Logging;
using PayLink.Application.Abstractions;
using PayLink.Application.Messaging;
using RabbitMQ.Client;

namespace PayLink.Infrastructure.Messaging;

// Sends one message to the topic exchange. It connects on first use, so the application starts even when the broker is not ready,
// and it throws MessageBusUnavailableException when the broker cannot be reached (the outbox relay then tries again later).
public sealed class RabbitMqPublisher(RabbitMqOptions options, ILogger<RabbitMqPublisher> logger) : IMessagePublisher, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1); // a channel is not safe for two simultaneous publishes
    private IConnection? _connection;
    private IChannel? _channel;

    public async Task PublishAsync(string routingKey, string payload, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var channel = await GetChannelAsync(cancellationToken);
            var properties = new BasicProperties { Persistent = true, ContentType = "application/json" };
            await channel.BasicPublishAsync(
                exchange: options.Exchange,
                routingKey: routingKey,
                mandatory: false,
                basicProperties: properties,
                body: Encoding.UTF8.GetBytes(payload),
                cancellationToken: cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not publish '{RoutingKey}' to RabbitMQ at {Host}", routingKey, options.HostName);
            Reset();
            throw new MessageBusUnavailableException($"The message broker is not answering ({options.HostName}).", ex);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true }) return _channel;

        Reset();
        _connection = await RabbitMqConnection.OpenAsync(options, cancellationToken);
        _channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await RabbitMqTopology.DeclareAsync(_channel, options.Exchange, cancellationToken);
        return _channel;
    }

    private void Reset()
    {
        try { _channel?.Dispose(); } catch { /* already broken */ }
        try { _connection?.Dispose(); } catch { /* already broken */ }
        _channel = null;
        _connection = null;
    }

    public ValueTask DisposeAsync()
    {
        Reset();
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }
}
