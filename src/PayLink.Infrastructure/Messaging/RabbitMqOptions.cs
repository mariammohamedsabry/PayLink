namespace PayLink.Infrastructure.Messaging;

public sealed record RabbitMqOptions(string HostName, int Port, string UserName, string Password, string Exchange = "paylink.events")
{
    // Reads the broker settings through a lookup function (same style as the biller settings).
    public static RabbitMqOptions From(Func<string, string?> setting) => new(
        setting("RabbitMq:HostName") ?? "localhost",
        int.TryParse(setting("RabbitMq:Port"), out var port) ? port : 5672,
        setting("RabbitMq:UserName") ?? "paylink",
        setting("RabbitMq:Password") ?? "paylink-dev",
        setting("RabbitMq:Exchange") ?? "paylink.events");
}
