using PayLink.Application.Abstractions;

namespace PayLink.Application.Audit;

// One instance per request. The API sets it once; the database layer reads it when it audits a money movement.
public sealed class AuditActor : IAuditActor
{
    public string Name { get; private set; } = "system";

    public void Set(string actor)
    {
        if (string.IsNullOrWhiteSpace(actor)) throw new ArgumentException("Who did it is required.", nameof(actor));
        Name = actor.Trim();
    }
}
