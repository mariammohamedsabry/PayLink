using PayLink.Application.Payments;

namespace PayLink.Api;

// Every few seconds: ask the biller again about Unknown payments whose check is due (1, 5 and 15 minutes after the timeout).
public sealed class UnknownPaymentWorker(IServiceScopeFactory scopeFactory, ILogger<UnknownPaymentWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<UnknownPaymentRetryService>().ProcessDueAsync(stoppingToken);
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "A status check pass for Unknown payments failed");
                try { await Task.Delay(Interval, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
    }
}
