using PayLink.Application.Notifications;

namespace PayLink.Api;

// Delivers pending notifications every few seconds and retries failed ones (FR-23).
public sealed class NotificationWorker(
    IServiceScopeFactory scopeFactory,
    NotificationOptions options,
    ILogger<NotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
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
                // Typically the database is not ready yet (the app is starting); try again on the next round.
                logger.LogWarning(ex, "A notification delivery pass failed");
                try { await Task.Delay(options.PollInterval, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
    }
}
