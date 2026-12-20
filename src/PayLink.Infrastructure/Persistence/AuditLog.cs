using PayLink.Application.Abstractions;
using PayLink.Domain.Audit;

namespace PayLink.Infrastructure.Persistence;

// Adds the record to the current unit of work; the caller's SaveChanges stores it together with the business change.
public sealed class AuditLog(PayLinkDbContext dbContext) : IAuditLog
{
    public Task RecordAsync(AuditRecord record, CancellationToken cancellationToken)
    {
        dbContext.AuditRecords.Add(record);
        return Task.CompletedTask;
    }
}
