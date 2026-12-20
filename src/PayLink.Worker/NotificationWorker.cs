using PayLink.Application.Notifications;

namespace PayLink.Worker;

// Delivers pending notifications every few seconds and retries failed ones (FR-23).
// Moved from the API to the worker service: the messages are queued by the events, delivered here.
public sealed class NotificationWorker(
    IServiceScopeFactory scopeFactory,
    NotificationOptions options,
    SchemaReadyGate gate,
    ILogger<NotificationWorker> logger) : BackgroundService
{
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
            try
            {
                using var scope = scopeFactory.CreateScope();
                var delivery = scope.ServiceProvider.GetRequiredService<NotificationDeliveryService>();
                await delivery.ProcessDueAsync(stoppingToken);
                await Task.Delay(options.PollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "A notification delivery pass failed");
                try { await Task.Delay(options.PollInterval, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
    }
}
