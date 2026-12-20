using Microsoft.EntityFrameworkCore;
using PayLink.Infrastructure.Persistence;

namespace PayLink.Worker;

// The API applies the database migrations when it starts. The worker must not touch the database before that is done,
// so every part of it waits here first. It also loads the editable fee and limit values (FR-24), like the API does.
public sealed class SchemaReadyGate(IServiceScopeFactory scopeFactory, ILogger<SchemaReadyGate> logger)
{
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(3);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private volatile bool _ready;

    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        if (_ready) return;

        await _lock.WaitAsync(cancellationToken);
        try
        {
            while (!_ready)
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<PayLinkDbContext>();

                    if (await db.Database.CanConnectAsync(cancellationToken) && !(await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
                    {
                        await scope.ServiceProvider.GetRequiredService<SettingsStore>().LoadCacheAsync(cancellationToken);
                        _ready = true;
                        logger.LogInformation("The database is ready");
                        break;
                    }

                    logger.LogInformation("Waiting for the API to apply the database migrations...");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogInformation("The database is not ready yet: {Message}", ex.Message);
                }

                await Task.Delay(Delay, cancellationToken);
            }
        }
        finally
        {
            _lock.Release();
        }
    }
}
