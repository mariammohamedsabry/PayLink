using System.Net;
using System.Net.Http.Json;
using PayLink.Application.Payments;

namespace PayLink.Infrastructure.Billers;

// Adapter for ElectroCo (REST, JSON, amounts in pounds). Hides the protocol from Payment Processing.
public sealed class ElectroCoGateway(HttpClient http) : IBillerGateway
{
    public string BillerCode => "ELECTROCO";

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

    private sealed record ElectroCoError(string? ErrorCode, string? Message);
}
