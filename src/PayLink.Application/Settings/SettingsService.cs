using PayLink.Application.Abstractions;
using PayLink.Domain.Audit;

namespace PayLink.Application.Settings;

public sealed record SettingValue(string Key, string Description, string Value);

// FR-24: an administrator edits fee and limit values without redeploying. Every change is audited (FR-25).
public sealed class SettingsService(ISettingsStore store, IAuditLog audit)
{
    public async Task<IReadOnlyList<SettingValue>> ListAsync(CancellationToken cancellationToken = default)
    {
        var effective = await store.GetEffectiveAsync(cancellationToken);
        return EditableSettings.All
            .Select(definition => new SettingValue(definition.Key, definition.Description, ValueOf(effective, definition)))
            .ToList();
    }

    public async Task<SettingValue> UpdateAsync(
        string key, string value, string actor, string reason, CancellationToken cancellationToken = default)
    {
        var definition = EditableSettings.Find(key)
            ?? throw new ArgumentException($"'{key}' is not a setting that can be edited.", nameof(key));

        var text = value?.Trim() ?? string.Empty;
        var number = definition.Parse(text)
            ?? throw new ArgumentException($"'{key}' must be {definition.RuleText}.", nameof(value));

        var effective = await store.GetEffectiveAsync(cancellationToken);
        EnsureRangesStillMakeSense(definition.Key, number, effective);

        // Built before anything is stored: a missing who or why stops the change.
        var record = AuditRecord.Create(actor, "SettingChanged", reason, "Setting", definition.Key);

        await store.SetAsync(definition.Key, text, cancellationToken);
        await audit.RecordAsync(record, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);

        return new SettingValue(definition.Key, definition.Description, text);
    }

    // A minimum above the maximum, or a basic limit above the verified limit, would make the rules contradict each other.
    private static void EnsureRangesStillMakeSense(string key, decimal number, IReadOnlyDictionary<string, string> effective)
    {
        switch (key)
        {
            case EditableSettings.MinimumPayment when number > Current(effective, EditableSettings.MaximumPayment):
                throw new ArgumentException("The minimum payment cannot be above the maximum payment.");
            case EditableSettings.MaximumPayment when number < Current(effective, EditableSettings.MinimumPayment):
                throw new ArgumentException("The maximum payment cannot be below the minimum payment.");
            case EditableSettings.DailyBasic when number > Current(effective, EditableSettings.DailyVerified):
                throw new ArgumentException("The basic daily limit cannot be above the verified daily limit.");
            case EditableSettings.DailyVerified when number < Current(effective, EditableSettings.DailyBasic):
                throw new ArgumentException("The verified daily limit cannot be below the basic daily limit.");
        }
    }

    private static decimal Current(IReadOnlyDictionary<string, string> effective, string key)
    {
        var definition = EditableSettings.Find(key)!;
        return definition.Parse(ValueOf(effective, definition)) ?? throw new InvalidOperationException($"The stored value of '{key}' is not valid.");
    }

    private static string ValueOf(IReadOnlyDictionary<string, string> effective, SettingDefinition definition) =>
        effective.TryGetValue(definition.Key, out var value) ? value : definition.Default;
}
