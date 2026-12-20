namespace PayLink.Domain.Settings;

// FR-24: one editable fee or limit value that an administrator changed. A key without a row keeps its value from appsettings.json.
public class SettingOverride
{
    private SettingOverride() { } // For Entity Framework Core.

    public SettingOverride(string key, string value)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("The setting key is required.", nameof(key));
        Key = key;
        Change(value);
    }

    public string Key { get; private set; } = null!;
    public string Value { get; private set; } = null!;
    public DateTime UpdatedAt { get; private set; }

    public void Change(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("The setting value is required.", nameof(value));
        Value = value.Trim();
        UpdatedAt = DateTime.UtcNow;
    }
}
