using PayLink.Domain.Reconciliation;

namespace PayLink.Application.Abstractions;

public interface IReconciliationStore
{
    Task AddAsync(ReconciliationRun run, CancellationToken cancellationToken);
    Task<ReconciliationRun?> GetAsync(long runId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ReconciliationRun>> ListAsync(int maxCount, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
