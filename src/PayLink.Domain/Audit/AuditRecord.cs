using PayLink.Domain.Wallet;

namespace PayLink.Domain.Audit;

// FR-25: who did it, when, and why. Written for every money movement and every administrative action.
// Records are append-only: nothing edits or deletes them.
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

    public static AuditRecord Create(string actor, string action, string reason, string? referenceType = null, string? referenceId = null)
    {
        if (string.IsNullOrWhiteSpace(actor)) throw new ArgumentException("Who did it is required.", nameof(actor));
        if (string.IsNullOrWhiteSpace(action)) throw new ArgumentException("What was done is required.", nameof(action));
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Why it was done is required.", nameof(reason));

        return new AuditRecord
        {
            Actor = actor.Trim(),
            Action = action.Trim(),
            Reason = reason.Trim(),
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            OccurredAt = DateTime.UtcNow
        };
    }

    // Every money movement is a journal transaction, so one audit record per journal covers all of them (NFR-05).
    // The journal's own reason says why; the database fills in the link when the journal is saved.
    public static AuditRecord ForJournal(JournalTransaction journal, string actor)
    {
        ArgumentNullException.ThrowIfNull(journal);

        var record = Create(actor, $"Journal.{journal.Type}", journal.Reason, "JournalTransaction");
        record.Journal = journal;
        return record;
    }
}
