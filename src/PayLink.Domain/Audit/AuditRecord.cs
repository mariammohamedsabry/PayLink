using PayLink.Domain.Wallet;

namespace PayLink.Domain.Audit;

// FR-25: who did it, when, and why. Written for every money movement and every administrative action.
// TDD red step: this is only a skeleton so the tests compile. The behaviour is written in the next step.
public class AuditRecord
{
    private AuditRecord() { } // For Entity Framework Core.

    public long AuditRecordId { get; private set; }
    public string Actor { get; private set; } = null!;
    public string Action { get; private set; } = null!;
    public string Reason { get; private set; } = null!;
    public string? ReferenceType { get; private set; }
    public string? ReferenceId { get; private set; }
    public JournalTransaction? Journal { get; private set; }
    public DateTime OccurredAt { get; private set; }

    public static AuditRecord Create(string actor, string action, string reason, string? referenceType = null, string? referenceId = null) =>
        throw new NotImplementedException("TDD red step.");

    public static AuditRecord ForJournal(JournalTransaction journal, string actor) =>
        throw new NotImplementedException("TDD red step.");
}
