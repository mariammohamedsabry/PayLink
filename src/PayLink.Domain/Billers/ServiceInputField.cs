namespace PayLink.Domain.Billers;

public enum InputFieldType
{
    Text,
    Number
}

public sealed class ServiceInputField
{
    private ServiceInputField() { } // For EF Core.

    public ServiceInputField(
        long billerServiceId,
        string name,
        string label,
        InputFieldType fieldType,
        bool isRequired,
        int displayOrder,
        int? minLength = null,
        int? maxLength = null,
        string? validationPattern = null)
    {
        if (billerServiceId <= 0) throw new ArgumentOutOfRangeException(nameof(billerServiceId));
        if (displayOrder < 0) throw new ArgumentOutOfRangeException(nameof(displayOrder));
        if (!Enum.IsDefined(fieldType)) throw new ArgumentOutOfRangeException(nameof(fieldType));
        if (minLength is < 0 || maxLength is < 1 || (minLength.HasValue && maxLength.HasValue && minLength > maxLength))
            throw new ArgumentException("Input field length limits are invalid.");

        BillerServiceId = billerServiceId;
        Name = NormalizeIdentifier(name);
        Label = Biller.RequiredText(label, nameof(label), 100);
        FieldType = fieldType;
        IsRequired = isRequired;
        DisplayOrder = displayOrder;
        MinLength = minLength;
        MaxLength = maxLength;
        ValidationPattern = Biller.NormalizeOptionalText(validationPattern, 250);
        IsActive = true;
    }

    public long ServiceInputFieldId { get; private set; }
    public long BillerServiceId { get; private set; }
    public string Name { get; private set; } = null!;
    public string Label { get; private set; } = null!;
    public InputFieldType FieldType { get; private set; }
    public bool IsRequired { get; private set; }
    public int DisplayOrder { get; private set; }
    public int? MinLength { get; private set; }
    public int? MaxLength { get; private set; }
    public string? ValidationPattern { get; private set; }
    public bool IsActive { get; private set; }

    public void SetActive(bool isActive) => IsActive = isActive;

    private static string NormalizeIdentifier(string value)
    {
        var normalized = Biller.RequiredText(value, nameof(value), 50).ToLowerInvariant();
        if (normalized.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            throw new ArgumentException("Input field name may contain only letters, digits, and underscores.", nameof(value));
        return normalized;
    }
}
