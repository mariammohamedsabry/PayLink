using PayLink.Domain.Common;
using PayLink.Domain.Fees;

namespace PayLink.Application.Fees;

public interface IFeeCalculator
{
    decimal Calculate(string billerCode, decimal amount);
}

public sealed class FeeCalculator : IFeeCalculator
{
    private readonly Dictionary<string, IFeeStrategy> _strategies;
    private readonly PromotionPeriod? _promotion;
    private readonly TimeProvider _clock;

    public FeeCalculator(
        IReadOnlyDictionary<string, IFeeStrategy> strategiesByBillerCode,
        PromotionPeriod? promotion = null,
        TimeProvider? clock = null)
    {
        _strategies = new Dictionary<string, IFeeStrategy>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in strategiesByBillerCode) _strategies[pair.Key] = pair.Value;
        _promotion = promotion;
        _clock = clock ?? TimeProvider.System;
    }

    public decimal Calculate(string billerCode, decimal amount)
    {
        if (!_strategies.TryGetValue(billerCode, out var strategy))
            throw new KeyNotFoundException($"No fee rule is configured for biller '{billerCode}'.");

        if (_promotion is not null && string.Equals(_promotion.BillerCode, billerCode, StringComparison.OrdinalIgnoreCase))
        {
            var now = _clock.GetUtcNow().UtcDateTime;
            if (now >= _promotion.StartUtc && now <= _promotion.EndUtc) return 0m;
        }

        return Money.Round(strategy.Calculate(amount));
    }
}
