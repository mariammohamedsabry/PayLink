namespace PayLink.Infrastructure.Persistence;

// Holds the values an administrator changed (FR-24) in memory, on top of appsettings.json, so building the options of a
// request does not need a database round trip. One instance for the whole application: a change is visible to the
// next request as soon as it is stored. (One application instance only; several instances would need a shared cache.)
public sealed class SettingsCache(Func<string, string?> defaults)
{
    private readonly object _gate = new();
    private volatile IReadOnlyDictionary<string, string> _overrides = new Dictionary<string, string>();

    // The value in force: the administrator's override if there is one, otherwise the configured default.
    public string? Get(string key) => _overrides.TryGetValue(key, out var value) ? value : defaults(key);

    public string? Default(string key) => defaults(key);

    public void Replace(IReadOnlyDictionary<string, string> overrides) =>
        _overrides = new Dictionary<string, string>(overrides);

    public void Apply(IReadOnlyDictionary<string, string> changes)
    {
        lock (_gate)
        {
            var merged = new Dictionary<string, string>(_overrides);
            foreach (var change in changes) merged[change.Key] = change.Value;
            _overrides = merged;
        }
    }
}
