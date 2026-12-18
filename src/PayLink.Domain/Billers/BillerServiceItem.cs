namespace PayLink.Domain.Billers;

public enum InquiryMode
{
    Live,
    LocalQuote,
    Batch
}

public sealed class BillerServiceItem
{
    private BillerServiceItem() { } // For EF Core.

    public BillerServiceItem(
        long billerId,
        string code,
        string name,
        decimal minimumAmount,
        decimal maximumAmount,
        InquiryMode inquiryMode)
    {
        if (billerId <= 0) throw new ArgumentOutOfRangeException(nameof(billerId));
        ValidateAmounts(minimumAmount, maximumAmount);
        if (!Enum.IsDefined(inquiryMode)) throw new ArgumentOutOfRangeException(nameof(inquiryMode));

        BillerId = billerId;
        Code = Biller.RequiredText(code, nameof(code), 30).ToUpperInvariant();
        if (Code.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new ArgumentException("Service code may contain only letters, digits, and hyphens.", nameof(code));
        Name = Biller.RequiredText(name, nameof(name), 100);
        MinimumAmount = minimumAmount;
        MaximumAmount = maximumAmount;
        InquiryMode = inquiryMode;
        Currency = "EGP";
        IsActive = true;
        CreatedAt = DateTime.UtcNow;
    }

    public long BillerServiceId { get; private set; }
    public long BillerId { get; private set; }
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public decimal MinimumAmount { get; private set; }
    public decimal MaximumAmount { get; private set; }
    public string Currency { get; private set; } = "EGP";
    public InquiryMode InquiryMode { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }

    public void UpdateDetails(string name, decimal minimumAmount, decimal maximumAmount, InquiryMode inquiryMode)
    {
        ValidateAmounts(minimumAmount, maximumAmount);
        if (!Enum.IsDefined(inquiryMode)) throw new ArgumentOutOfRangeException(nameof(inquiryMode));
        Name = Biller.RequiredText(name, nameof(name), 100);
        MinimumAmount = minimumAmount;
        MaximumAmount = maximumAmount;
        InquiryMode = inquiryMode;
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
        UpdatedAt = DateTime.UtcNow;
    }

    private static void ValidateAmounts(decimal minimumAmount, decimal maximumAmount)
    {
        if (minimumAmount < 5m) throw new ArgumentOutOfRangeException(nameof(minimumAmount), "The project minimum single-payment amount is 5 EGP.");
        if (maximumAmount > 10000m) throw new ArgumentOutOfRangeException(nameof(maximumAmount), "The project maximum single-payment amount is 10,000 EGP.");
        if (minimumAmount > maximumAmount)
            throw new ArgumentException("Minimum amount cannot exceed maximum amount.");
        if (decimal.Round(minimumAmount, 2) != minimumAmount || decimal.Round(maximumAmount, 2) != maximumAmount)
            throw new ArgumentException("Amounts may have at most two decimal places.");
    }
}
