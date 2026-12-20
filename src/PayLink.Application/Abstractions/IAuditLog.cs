using PayLink.Domain.Audit;

namespace PayLink.Application.Abstractions;

// Port for the audit log (FR-25). Infrastructure stores the records.
public interface IAuditLog
{
    Task RecordAsync(AuditRecord record, CancellationToken cancellationToken);
}
