using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PayLink.Application.Payments;

namespace PayLink.Infrastructure.Billers;

// Adapter for AquaCo (SOAP-style XML over HTTP, its own field names and error codes).
public sealed class AquaCoGateway(HttpClient http) : IBillerGateway, IBillerReporting
{
    public string BillerCode => "AQUACO";

    private readonly JsonBillerReporting _reporting = new(http, "aquaco");

    public Task<BillerPaymentRecord?> FindPaymentAsync(string reference, CancellationToken cancellationToken) =>
        _reporting.FindPaymentAsync(reference, cancellationToken);

    public Task<IReadOnlyList<BillerPaymentRecord>> GetSettlementAsync(DateOnly date, CancellationToken cancellationToken) =>
        _reporting.GetSettlementAsync(date, cancellationToken);

    public async Task<BillerPaymentResponse> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken)
    {
        if (!request.Inputs.TryGetValue("account_number", out var account) || string.IsNullOrWhiteSpace(account))
            return new BillerPaymentResponse(BillerOutcome.Refused, "MISSING_INPUT", "The water account number is required.");

        var xml = new XDocument(new XElement("PayBillRequest",
            new XElement("Ref", request.Reference),
            new XElement("Account", account),
            new XElement("Amount", request.Amount.ToString("F2", CultureInfo.InvariantCulture)))).ToString();

        using var content = new StringContent(xml, Encoding.UTF8, "text/xml");
        using var response = await http.PostAsync("aquaco/payments", content, cancellationToken);
        response.EnsureSuccessStatusCode(); // HTTP errors mean "unknown", not "refused"

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var root = XDocument.Parse(body).Root;
        var code = root?.Element("Code")?.Value ?? throw new InvalidOperationException("AquaCo answered without a result code.");
        var message = root?.Element("Message")?.Value;

        return code == "00"
            ? new BillerPaymentResponse(BillerOutcome.Confirmed)
            : new BillerPaymentResponse(BillerOutcome.Refused, code, message ?? "AquaCo refused the payment.");
    }

    public async Task<BillerInquiryResponse> InquireAsync(BillerInquiryRequest request, CancellationToken cancellationToken)
    {
        if (!request.Inputs.TryGetValue("account_number", out var account) || string.IsNullOrWhiteSpace(account))
            return new BillerInquiryResponse(false, ErrorCode: "MISSING_INPUT", Message: "The water account number is required.");

        var xml = new XDocument(new XElement("InquiryRequest", new XElement("Account", account))).ToString();
        using var content = new StringContent(xml, Encoding.UTF8, "text/xml");
        using var response = await http.PostAsync("aquaco/inquiry", content, cancellationToken);
        response.EnsureSuccessStatusCode();

        var root = XDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken)).Root;
        var code = root?.Element("Code")?.Value ?? throw new InvalidOperationException("AquaCo answered without a result code.");
        if (code != "00")
            return new BillerInquiryResponse(false, ErrorCode: code, Message: root?.Element("Message")?.Value ?? "AquaCo has no bill for this account.");

        var due = decimal.Parse(root!.Element("AmountDue")!.Value, NumberStyles.Number, CultureInfo.InvariantCulture);
        return new BillerInquiryResponse(true, due);
    }
}
