using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using PayLink.Application.Payments;

namespace PayLink.Infrastructure.Billers;

// Adapter for ElectroCo API v2 (the change request): other field names, amounts in piasters instead of pounds,
// and every request carries an HMAC-SHA256 signature. Nothing outside this file knows about any of that.
public sealed class ElectroCoV2Gateway(HttpClient http, string signingSecret) : IBillerGateway, IBillerReporting
{
    public string BillerCode => "ELECTROCO";

    public async Task<BillerPaymentResponse> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken)
    {
        if (!request.Inputs.TryGetValue("meter_number", out var meterNo) || string.IsNullOrWhiteSpace(meterNo))
            return new BillerPaymentResponse(BillerOutcome.Refused, "MISSING_INPUT", "The meter number is required.");

        var piasters = ToPiasters(request.Amount);
        using var message = new HttpRequestMessage(HttpMethod.Post, "electroco/v2/payments")
        {
            Content = JsonContent.Create(new { paymentReference = request.Reference, meterNo, amountPiasters = piasters })
        };
        message.Headers.Add("X-Signature", Sign($"{request.Reference}|{meterNo}|{piasters}"));

        // Anything but a clear answer (HTTP errors, a bad signature) throws, so the payment becomes Unknown and the money stays held.
        using var response = await http.SendAsync(message, cancellationToken);
        response.EnsureSuccessStatusCode();

        var answer = await response.Content.ReadFromJsonAsync<PayAnswer>(cancellationToken)
            ?? throw new InvalidOperationException("ElectroCo answered with an empty body.");

        return string.Equals(answer.Result, "PAID", StringComparison.OrdinalIgnoreCase)
            ? new BillerPaymentResponse(BillerOutcome.Confirmed)
            : new BillerPaymentResponse(BillerOutcome.Refused, answer.ReasonCode, answer.ReasonText ?? "ElectroCo rejected the payment.");
    }

    public async Task<BillerInquiryResponse> InquireAsync(BillerInquiryRequest request, CancellationToken cancellationToken)
    {
        if (!request.Inputs.TryGetValue("meter_number", out var meterNo) || string.IsNullOrWhiteSpace(meterNo))
            return new BillerInquiryResponse(false, ErrorCode: "MISSING_INPUT", Message: "The meter number is required.");

        using var message = Signed(HttpMethod.Get, $"electroco/v2/bills/{Uri.EscapeDataString(meterNo)}", meterNo);
        using var response = await http.SendAsync(message, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return new BillerInquiryResponse(false, ErrorCode: "EL2-404", Message: "No bill was found for this meter number.");

        response.EnsureSuccessStatusCode();
        var bill = await response.Content.ReadFromJsonAsync<BillAnswer>(cancellationToken)
            ?? throw new InvalidOperationException("ElectroCo answered with an empty bill.");
        return new BillerInquiryResponse(true, FromPiasters(bill.AmountDuePiasters));
    }

    public async Task<BillerPaymentRecord?> FindPaymentAsync(string reference, CancellationToken cancellationToken)
    {
        using var message = Signed(HttpMethod.Get, $"electroco/v2/payments/{Uri.EscapeDataString(reference)}", reference);
        using var response = await http.SendAsync(message, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;

        response.EnsureSuccessStatusCode();
        var row = await response.Content.ReadFromJsonAsync<PaymentRow>(cancellationToken);
        return row is null ? null : ToRecord(row);
    }

    public async Task<IReadOnlyList<BillerPaymentRecord>> GetSettlementAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var message = Signed(HttpMethod.Get, $"electroco/v2/settlement?date={day}", day);
        using var response = await http.SendAsync(message, cancellationToken);
        response.EnsureSuccessStatusCode();

        var rows = await response.Content.ReadFromJsonAsync<List<PaymentRow>>(cancellationToken) ?? [];
        return rows.Select(ToRecord).ToArray();
    }

    private HttpRequestMessage Signed(HttpMethod method, string url, string signedValue)
    {
        var message = new HttpRequestMessage(method, url);
        message.Headers.Add("X-Signature", Sign(signedValue));
        return message;
    }

    // Lower-case hex of HMAC-SHA256(secret, value).
    internal string Sign(string value) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(signingSecret), Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static long ToPiasters(decimal pounds) => (long)decimal.Round(pounds * 100m, 0, MidpointRounding.AwayFromZero);

    private static decimal FromPiasters(long piasters) => piasters / 100m;

    private static BillerPaymentRecord ToRecord(PaymentRow row) =>
        new(row.PaymentReference, FromPiasters(row.AmountPiasters), row.ReceivedAt);

    private sealed record PayAnswer(string? Result, string? ReasonCode, string? ReasonText);

    private sealed record BillAnswer(string? MeterNo, long AmountDuePiasters);

    private sealed record PaymentRow(string PaymentReference, long AmountPiasters, DateTime ReceivedAt);
}
