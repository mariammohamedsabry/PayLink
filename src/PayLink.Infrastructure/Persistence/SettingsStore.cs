using Microsoft.EntityFrameworkCore;
using PayLink.Application.Abstractions;
using PayLink.Application.Settings;
using PayLink.Domain.Settings;

namespace PayLink.Infrastructure.Persistence;

// Keeps administrator changes in the `settings` table (FR-24). SetAsync joins the caller's unit of work, like AuditLog:
// the change and its audit record are stored by one SaveChanges, then the in-memory cache is updated.
public sealed class SettingsStore(PayLinkDbContext dbContext, SettingsCache cache) : ISettingsStore
{
    private readonly Dictionary<string, string> _staged = [];

    public async Task<IReadOnlyDictionary<string, string>> GetEffectiveAsync(CancellationToken cancellationToken)
    {
        var stored = await dbContext.SettingOverrides
            .AsNoTracking()
            .ToDictionaryAsync(setting => setting.Key, setting => setting.Value, cancellationToken);

        var effective = new Dictionary<string, string>();
        foreach (var definition in EditableSettings.All)
            effective[definition.Key] = stored.TryGetValue(definition.Key, out var value)
                ? value
                : cache.Default(definition.Key) ?? definition.Default;
        return effective;
    }

    public async Task SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        var existing = await dbContext.SettingOverrides.SingleOrDefaultAsync(setting => setting.Key == key, cancellationToken);
        if (existing is null) dbContext.SettingOverrides.Add(new SettingOverride(key, value));
        else existing.Change(value);

        _staged[key] = value.Trim();
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
        cache.Apply(_staged);
        _staged.Clear();
    }

    // Called once at start-up (after the migrations) so the values changed before a restart are used again.
    public async Task LoadCacheAsync(CancellationToken cancellationToken)
    {
        var stored = await dbContext.SettingOverrides
            .AsNoTracking()
            .ToDictionaryAsync(setting => setting.Key, setting => setting.Value, cancellationToken);
        cache.Replace(stored);
    }
}
