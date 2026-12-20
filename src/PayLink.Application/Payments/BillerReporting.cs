namespace PayLink.Application.Payments;

public sealed record BillerPaymentRecord(string Reference, decimal Amount, DateTime AtUtc);

// What PayLink can ask a biller after the fact: "do you have this payment?" and "send me your settlement file".
// Each biller adapter implements this next to IBillerGateway.
public interface IBillerReporting
{
    string BillerCode { get; }
    Task<BillerPaymentRecord?> FindPaymentAsync(string reference, CancellationToken cancellationToken);
    Task<IReadOnlyList<BillerPaymentRecord>> GetSettlementAsync(DateOnly date, CancellationToken cancellationToken);
}

public sealed class BillerReportingSources
{
    private readonly Dictionary<string, IBillerReporting> _sources;

    public BillerReportingSources(IEnumerable<IBillerReporting> sources)
    {
        _sources = sources.ToDictionary(s => s.BillerCode, StringComparer.OrdinalIgnoreCase);
    }

    public IBillerReporting Get(string billerCode) =>
        _sources.TryGetValue(billerCode, out var source)
            ? source
            : throw new KeyNotFoundException($"No settlement source is registered for biller '{billerCode}'.");
}
