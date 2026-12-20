using System.Net;
using System.Net.Http.Json;
using PayLink.Application.Payments;

namespace PayLink.Infrastructure.Billers;

// Adapter for ElectroCo (REST, JSON, amounts in pounds). Hides the protocol from Payment Processing.
public sealed class ElectroCoGateway(HttpClient http) : IBillerGateway, IBillerReporting
{
    public string BillerCode => "ELECTROCO";

    private readonly JsonBillerReporting _reporting = new(http, "electroco");

    public Task<BillerPaymentRecord?> FindPaymentAsync(string reference, CancellationToken cancellationToken) =>
        _reporting.FindPaymentAsync(reference, cancellationToken);

    public Task<IReadOnlyList<BillerPaymentRecord>> GetSettlementAsync(DateOnly date, CancellationToken cancellationToken) =>
        _reporting.GetSettlementAsync(date, cancellationToken);

    public async Task<BillerPaymentResponse> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken)
    {
        if (!request.Inputs.TryGetValue("meter_number", out var meterNumber) || string.IsNullOrWhiteSpace(meterNumber))
            return new BillerPaymentResponse(BillerOutcome.Refused, "MISSING_INPUT", "The meter number is required.");

        using var response = await http.PostAsJsonAsync(
            "electroco/payments",
            new { reference = request.Reference, meterNumber, amount = request.Amount },
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            var error = await response.Content.ReadFromJsonAsync<ElectroCoError>(cancellationToken);
            return new BillerPaymentResponse(BillerOutcome.Refused, error?.ErrorCode, error?.Message ?? "ElectroCo refused the payment.");
        }

        // Any other failure (for example HTTP 500) throws: we cannot tell whether the biller received the payment,
        // so Payment Processing keeps the money held and marks the payment Unknown.
        response.EnsureSuccessStatusCode();
        return new BillerPaymentResponse(BillerOutcome.Confirmed);
    }

    public async Task<BillerInquiryResponse> InquireAsync(BillerInquiryRequest request, CancellationToken cancellationToken)
    {
        if (!request.Inputs.TryGetValue("meter_number", out var meterNumber) || string.IsNullOrWhiteSpace(meterNumber))
            return new BillerInquiryResponse(false, ErrorCode: "MISSING_INPUT", Message: "The meter number is required.");

        using var response = await http.GetAsync($"electroco/bills/{Uri.EscapeDataString(meterNumber)}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return new BillerInquiryResponse(false, ErrorCode: "EL-404", Message: "No bill was found for this meter number.");

        response.EnsureSuccessStatusCode();
        var bill = await response.Content.ReadFromJsonAsync<ElectroCoBill>(cancellationToken)
            ?? throw new InvalidOperationException("ElectroCo answered with an empty bill.");
        return new BillerInquiryResponse(true, bill.AmountDue);
    }

    private sealed record ElectroCoError(string? ErrorCode, string? Message);

    private sealed record ElectroCoBill(string? MeterNumber, decimal AmountDue);
}
