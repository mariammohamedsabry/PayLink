namespace PayLink.Domain.Billers;

public sealed class Biller
{
    private Biller() { } // For EF Core.

    public Biller(string code, string name, string? description = null)
    {
        Code = NormalizeCode(code);
        Name = RequiredText(name, nameof(name), 100);
        Description = NormalizeOptionalText(description, 500);
        IsActive = true;
        CreatedAt = DateTime.UtcNow;
    }

    public long BillerId { get; private set; }
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string? Description { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }

    public void UpdateDetails(string name, string? description)
    {
        Name = RequiredText(name, nameof(name), 100);
        Description = NormalizeOptionalText(description, 500);
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
        UpdatedAt = DateTime.UtcNow;
    }

    private static string NormalizeCode(string value)
    {
        var code = RequiredText(value, nameof(Code), 30).ToUpperInvariant();
        if (code.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new ArgumentException("Biller code may contain only letters, digits, and hyphens.", nameof(value));
        return code;
    }

    internal static string RequiredText(string value, string parameterName, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("A value is required.", parameterName);

        var normalized = value.Trim();
        if (normalized.Length > maxLength)
            throw new ArgumentException($"A value cannot exceed {maxLength} characters.", parameterName);
        return normalized;
    }

    internal static string? NormalizeOptionalText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        if (normalized.Length > maxLength)
            throw new ArgumentException($"A value cannot exceed {maxLength} characters.", nameof(value));
        return normalized;
    }
}
