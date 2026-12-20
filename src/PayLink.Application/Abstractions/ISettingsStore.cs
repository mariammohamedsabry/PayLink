namespace PayLink.Application.Abstractions;

// Where the editable business values live (FR-24). The implementation keeps overrides in the database on top of appsettings.json.
public interface ISettingsStore
{
    // The value in force today for every editable key (database override if there is one, otherwise appsettings.json).
    Task<IReadOnlyDictionary<string, string>> GetEffectiveAsync(CancellationToken cancellationToken);

    // Joins the caller's unit of work, like IAuditLog: it is stored by the next SaveChangesAsync.
    Task SetAsync(string key, string value, CancellationToken cancellationToken);

    // Stores the staged changes and makes the new values visible to the next request, without restarting the application.
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
