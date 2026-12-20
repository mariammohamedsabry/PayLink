namespace PayLink.Application.Abstractions;

// Port to the message broker. Throws MessageBusUnavailableException when the broker cannot be reached.
public interface IMessagePublisher
{
    Task PublishAsync(string routingKey, string payload, CancellationToken cancellationToken);
}
