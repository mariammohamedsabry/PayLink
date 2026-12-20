using PayLink.Infrastructure;
using PayLink.Infrastructure.Billers;
using PayLink.Infrastructure.Messaging;
using PayLink.Worker;

// The worker service: consumes the events of the API from RabbitMQ (notifications, reconciliation requests)
// and delivers the queued notifications. It has no HTTP endpoints; it shares the database with the API.
var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("PayLink")
    ?? throw new InvalidOperationException("Connection string 'PayLink' is not configured. Set ConnectionStrings__PayLink.");
builder.Services.AddInfrastructure(connectionString);
builder.Services.AddBillerGateways(key => builder.Configuration[key]);
builder.Services.AddPaymentProcessing(key => builder.Configuration[key]);
builder.Services.AddRabbitMq(key => builder.Configuration[key]);

builder.Services.AddSingleton<SchemaReadyGate>();
builder.Services.AddHostedService<NotificationWorker>();

// Two consumers, two queues. AddSingleton (not AddHostedService) because both are the same type.
builder.Services.AddSingleton<IHostedService>(sp => new RabbitMqConsumerService(
    sp.GetRequiredService<RabbitMqOptions>(), RabbitMqTopology.NotificationsQueue, EventHandlers.HandleNotificationEventAsync,
    sp.GetRequiredService<IServiceScopeFactory>(), sp.GetRequiredService<SchemaReadyGate>(),
    sp.GetRequiredService<ILoggerFactory>().CreateLogger("PayLink.Worker.Notifications")));

builder.Services.AddSingleton<IHostedService>(sp => new RabbitMqConsumerService(
    sp.GetRequiredService<RabbitMqOptions>(), RabbitMqTopology.ReconciliationQueue, EventHandlers.HandleReconciliationEventAsync,
    sp.GetRequiredService<IServiceScopeFactory>(), sp.GetRequiredService<SchemaReadyGate>(),
    sp.GetRequiredService<ILoggerFactory>().CreateLogger("PayLink.Worker.Reconciliation")));

await builder.Build().RunAsync();
