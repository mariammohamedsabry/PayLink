namespace PayLink.Domain.Fees;

// Strategy pattern: each biller type has its own way of calculating the service fee.
public interface IFeeStrategy
{
    decimal Calculate(decimal amount);
}

public sealed class FixedFee(decimal fee) : IFeeStrategy
{
    public decimal Calculate(decimal amount) => fee;
}

public sealed class PercentageFee(decimal rate, decimal minimumFee) : IFeeStrategy
{
    public decimal Calculate(decimal amount) => Math.Max(minimumFee, amount * rate);
}

public sealed class TieredFee(decimal threshold, decimal feeUpToThreshold, decimal feeAboveThreshold) : IFeeStrategy
{
    public decimal Calculate(decimal amount) => amount <= threshold ? feeUpToThreshold : feeAboveThreshold;
}

// During a promotion the fee is 0 for one chosen biller (configurable dates).
public sealed record PromotionPeriod(string BillerCode, DateTime StartUtc, DateTime EndUtc);
