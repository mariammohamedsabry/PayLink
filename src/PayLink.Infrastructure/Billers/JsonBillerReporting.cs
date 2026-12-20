using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using PayLink.Application.Payments;

namespace PayLink.Infrastructure.Billers;

// Settlement lookups for billers whose reporting endpoints return JSON: /{biller}/payments/{reference} and /{biller}/settlement?date=...
internal sealed class JsonBillerReporting(HttpClient http, string path)
{
    public async Task<BillerPaymentRecord?> FindPaymentAsync(string reference, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync($"{path}/payments/{Uri.EscapeDataString(reference)}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;

        response.EnsureSuccessStatusCode();
        var row = await response.Content.ReadFromJsonAsync<Row>(cancellationToken);
        return row is null ? null : new BillerPaymentRecord(row.Reference, row.Amount, row.AtUtc);
    }

    public async Task<IReadOnlyList<BillerPaymentRecord>> GetSettlementAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var url = $"{path}/settlement?date={date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
        var rows = await http.GetFromJsonAsync<List<Row>>(url, cancellationToken) ?? [];
        return rows.Select(row => new BillerPaymentRecord(row.Reference, row.Amount, row.AtUtc)).ToArray();
    }

    private sealed record Row(string Reference, decimal Amount, DateTime AtUtc);
}
