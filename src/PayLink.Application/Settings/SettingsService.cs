using PayLink.Application.Abstractions;

namespace PayLink.Application.Settings;

public sealed record SettingValue(string Key, string Description, string Value);

// FR-24: an administrator edits fee and limit values without redeploying. Every change is audited (FR-25).
// TDD red step: only a skeleton so the tests compile. The behaviour is written in the next step.
public sealed class SettingsService(ISettingsStore store, IAuditLog audit)
{
    public Task<IReadOnlyList<SettingValue>> ListAsync(CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("TDD red step.");

    public Task<SettingValue> UpdateAsync(string key, string value, string actor, string reason, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("TDD red step.");
}
