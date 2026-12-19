using System.Net;
using System.Net.Http.Json;
using PayLink.Application.Payments;

namespace PayLink.Infrastructure.Billers;

// Adapter for TopUpNet (REST, JSON, asynchronous). It only says "accepted"; the real result arrives later at the callback URL.
public sealed class TopUpNetGateway(HttpClient http, string callbackUrl) : IBillerGateway
{
    public string BillerCode => "TOPUPNET";

    public async Task<BillerPaymentResponse> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken)
    {
        if (!request.Inputs.TryGetValue("phone_number", out var phoneNumber) || string.IsNullOrWhiteSpace(phoneNumber))
            return new BillerPaymentResponse(BillerOutcome.Refused, "MISSING_INPUT", "The mobile number is required.");

        using var response = await http.PostAsJsonAsync(
            "topupnet/topups",
            new { reference = request.Reference, phoneNumber, amount = request.Amount, callbackUrl },
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            var error = await response.Content.ReadFromJsonAsync<TopUpNetError>(cancellationToken);
            return new BillerPaymentResponse(BillerOutcome.Refused, error?.ErrorCode, error?.Message ?? "TopUpNet refused the top-up.");
        }

        response.EnsureSuccessStatusCode();
        return new BillerPaymentResponse(BillerOutcome.Accepted);
    }

    private sealed record TopUpNetError(string? ErrorCode, string? Message);
}
