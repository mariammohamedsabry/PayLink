using PayLink.Domain.Audit;

namespace PayLink.Application.Abstractions;

// Port for the audit log (FR-25). The record joins the caller's unit of work: it is saved by the same
// SaveChanges as the business change, so an action and its audit record commit together or not at all.
public interface IAuditLog
{
    Task RecordAsync(AuditRecord record, CancellationToken cancellationToken);
}
