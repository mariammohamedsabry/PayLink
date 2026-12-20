using RabbitMQ.Client;

namespace PayLink.Infrastructure.Messaging;

public static class RabbitMqConnection
{
    // The client recovers the connection, its channels and its consumers by itself after a network failure.
    public static Task<IConnection> OpenAsync(RabbitMqOptions options, CancellationToken cancellationToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = options.HostName,
            Port = options.Port,
            UserName = options.UserName,
            Password = options.Password,
            AutomaticRecoveryEnabled = true
        };
        return factory.CreateConnectionAsync(cancellationToken);
    }
}
