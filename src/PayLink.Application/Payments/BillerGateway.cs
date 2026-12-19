namespace PayLink.Application.Payments;

public enum BillerOutcome
{
    Confirmed,  // biller says paid
    Refused,    // biller says no
    Accepted    // asynchronous biller (TopUpNet): the answer comes later by callback
}

public sealed record BillerPaymentRequest(
    string Reference,
    string ServiceCode,
    IReadOnlyDictionary<string, string> Inputs,
    decimal Amount);

public sealed record BillerPaymentResponse(BillerOutcome Outcome, string? ErrorCode = null, string? Message = null);

public sealed record BillerInquiryRequest(string ServiceCode, IReadOnlyDictionary<string, string> Inputs);

public sealed record BillerInquiryResponse(bool Found, decimal AmountDue = 0m, string? ErrorCode = null, string? Message = null);

// Adapter pattern: one implementation per biller hides its protocol (JSON, XML, CSV).
public interface IBillerGateway
{
    string BillerCode { get; }

    // Asks the biller what the customer owes (FR-8). Billers without a live inquiry throw NotSupportedException.
    Task<BillerInquiryResponse> InquireAsync(BillerInquiryRequest request, CancellationToken cancellationToken);

    Task<BillerPaymentResponse> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken);
}

// Factory pattern: Payment Processing asks for a gateway by biller code and never knows the concrete type.
public interface IBillerGatewayFactory
{
    IBillerGateway Get(string billerCode);
}

public sealed class BillerGatewayFactory : IBillerGatewayFactory
{
    private readonly Dictionary<string, IBillerGateway> _gateways;

    public BillerGatewayFactory(IEnumerable<IBillerGateway> gateways)
    {
        _gateways = gateways.ToDictionary(g => g.BillerCode, StringComparer.OrdinalIgnoreCase);
    }

    public IBillerGateway Get(string billerCode) =>
        _gateways.TryGetValue(billerCode, out var gateway)
            ? gateway
            : throw new KeyNotFoundException($"No integration is registered for biller '{billerCode}'.");
}
