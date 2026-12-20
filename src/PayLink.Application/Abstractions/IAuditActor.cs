namespace PayLink.Application.Abstractions;

// Who is causing the money movements of the current request (the "who" of FR-25). "system" for background work.
public interface IAuditActor
{
    string Name { get; }
}
