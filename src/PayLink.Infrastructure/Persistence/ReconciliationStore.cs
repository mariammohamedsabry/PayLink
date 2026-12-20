using Microsoft.EntityFrameworkCore;
using PayLink.Application.Abstractions;
using PayLink.Domain.Reconciliation;

namespace PayLink.Infrastructure.Persistence;

public sealed class ReconciliationStore(PayLinkDbContext dbContext) : IReconciliationStore
{
    public Task AddAsync(ReconciliationRun run, CancellationToken cancellationToken)
    {
        dbContext.ReconciliationRuns.Add(run);
        return Task.CompletedTask;
    }

    public Task<ReconciliationRun?> GetAsync(long runId, CancellationToken cancellationToken) =>
        dbContext.ReconciliationRuns
            .AsNoTracking()
            .Include(run => run.Differences)
            .SingleOrDefaultAsync(run => run.RunId == runId, cancellationToken);

    public async Task<IReadOnlyList<ReconciliationRun>> ListAsync(int maxCount, CancellationToken cancellationToken) =>
        await dbContext.ReconciliationRuns
            .AsNoTracking()
            .Include(run => run.Differences)
            .OrderByDescending(run => run.RunId)
            .Take(maxCount)
            .ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
