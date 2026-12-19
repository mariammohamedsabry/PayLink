using System.Net;
using System.Text;
using PayLink.Application.Payments;
using PayLink.Infrastructure.Billers;

namespace PayLink.Tests;

public class BillerGatewayTests
{
    private sealed class StubHandler(HttpStatusCode status, string body, string mediaType = "application/json") : HttpMessageHandler
    {
        public string? RequestBody { get; private set; }
        public string? RequestPath { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestPath = request.RequestUri!.AbsolutePath;
            RequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
        }
    }

    private static HttpClient Client(StubHandler handler) => new(handler) { BaseAddress = new Uri("http://biller.test/") };

    private static BillerPaymentRequest Request(string input, string value, decimal amount = 350m) =>
        new("PL-ABC123", "SERVICE", new Dictionary<string, string> { [input] = value }, amount);

    // ---------- ElectroCo (JSON) ----------

    [Fact]
    public async Task ElectroCo_Paid_IsConfirmedAndSendsJsonFields()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"status":"paid","transactionId":"EC-1"}""");

        var response = await new ElectroCoGateway(Client(handler)).PayAsync(Request("meter_number", "1234567"), default);

        Assert.Equal(BillerOutcome.Confirmed, response.Outcome);
        Assert.Equal("/electroco/payments", handler.RequestPath);
        Assert.Contains("\"meterNumber\":\"1234567\"", handler.RequestBody);
        Assert.Contains("\"reference\":\"PL-ABC123\"", handler.RequestBody);
        Assert.Contains("350", handler.RequestBody);
    }

    [Fact]
    public async Task ElectroCo_Rejected_IsRefusedWithTheBillersMessage()
    {
        var handler = new StubHandler(HttpStatusCode.UnprocessableEntity, """{"status":"rejected","errorCode":"EL-404","message":"Meter number not found"}""");

        var response = await new ElectroCoGateway(Client(handler)).PayAsync(Request("meter_number", "1234567"), default);

        Assert.Equal(BillerOutcome.Refused, response.Outcome);
        Assert.Equal("EL-404", response.ErrorCode);
        Assert.Equal("Meter number not found", response.Message);
    }

    [Fact]
    public async Task ElectroCo_ServerError_ThrowsSoThePaymentBecomesUnknownNotRefunded() =>
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new ElectroCoGateway(Client(new StubHandler(HttpStatusCode.InternalServerError, ""))).PayAsync(Request("meter_number", "1234567"), default));

    [Fact]
    public async Task ElectroCo_MissingMeterNumber_IsRefusedWithoutCallingTheBiller()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "{}");

        var response = await new ElectroCoGateway(Client(handler)).PayAsync(Request("other", "x"), default);

        Assert.Equal(BillerOutcome.Refused, response.Outcome);
        Assert.True(handler.RequestPath is null);
    }

    // ---------- AquaCo (XML) ----------

    [Fact]
    public async Task AquaCo_CodeZeroZero_IsConfirmedAndSendsXmlFields()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "<PayBillResponse><Code>00</Code><Message>OK</Message></PayBillResponse>", "text/xml");

        var response = await new AquaCoGateway(Client(handler)).PayAsync(Request("account_number", "998877", 200.5m), default);

        Assert.Equal(BillerOutcome.Confirmed, response.Outcome);
        Assert.Equal("/aquaco/payments", handler.RequestPath);
        Assert.Contains("<Ref>PL-ABC123</Ref>", handler.RequestBody);
        Assert.Contains("<Account>998877</Account>", handler.RequestBody);
        Assert.Contains("<Amount>200.50</Amount>", handler.RequestBody);
    }

    [Fact]
    public async Task AquaCo_ErrorCode_IsRefusedWithCodeAndMessage()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "<PayBillResponse><Code>E201</Code><Message>Amount is above the bill</Message></PayBillResponse>", "text/xml");

        var response = await new AquaCoGateway(Client(handler)).PayAsync(Request("account_number", "998877"), default);

        Assert.Equal(BillerOutcome.Refused, response.Outcome);
        Assert.Equal("E201", response.ErrorCode);
        Assert.Equal("Amount is above the bill", response.Message);
    }

    [Fact]
    public async Task AquaCo_ServiceUnavailable_ThrowsSoThePaymentBecomesUnknown() =>
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new AquaCoGateway(Client(new StubHandler(HttpStatusCode.ServiceUnavailable, ""))).PayAsync(Request("account_number", "998877"), default));

    // ---------- TopUpNet (async JSON) ----------

    [Fact]
    public async Task TopUpNet_Accepted_ReturnsAcceptedAndSendsTheCallbackUrl()
    {
        var handler = new StubHandler(HttpStatusCode.Accepted, """{"status":"accepted"}""");

        var response = await new TopUpNetGateway(Client(handler), "http://paylink.test/api/callbacks/topupnet")
            .PayAsync(Request("phone_number", "01012345678", 100m), default);

        Assert.Equal(BillerOutcome.Accepted, response.Outcome);
        Assert.Equal("/topupnet/topups", handler.RequestPath);
        Assert.Contains("\"phoneNumber\":\"01012345678\"", handler.RequestBody);
        Assert.Contains("http://paylink.test/api/callbacks/topupnet", handler.RequestBody);
    }

    [Fact]
    public async Task TopUpNet_Rejected_IsRefused()
    {
        var handler = new StubHandler(HttpStatusCode.UnprocessableEntity, """{"status":"rejected","errorCode":"TN-12","message":"Number not supported"}""");

        var response = await new TopUpNetGateway(Client(handler), "http://x").PayAsync(Request("phone_number", "01012345678"), default);

        Assert.Equal(BillerOutcome.Refused, response.Outcome);
        Assert.Equal("TN-12", response.ErrorCode);
    }

    // ---------- Inquiry (FR-8) ----------

    [Fact]
    public async Task ElectroCo_Inquiry_ReturnsTheAmountDue()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"meterNumber":"1234567","amountDue":236.00}""");

        var response = await new ElectroCoGateway(Client(handler)).InquireAsync(new BillerInquiryRequest("S", new Dictionary<string, string> { ["meter_number"] = "1234567" }), default);

        Assert.True(response.Found);
        Assert.Equal(236m, response.AmountDue);
        Assert.Equal("/electroco/bills/1234567", handler.RequestPath);
    }

    [Fact]
    public async Task ElectroCo_Inquiry_WhenNoBill_IsNotFoundRatherThanAnError()
    {
        var handler = new StubHandler(HttpStatusCode.NotFound, """{"errorCode":"EL-404"}""");

        var response = await new ElectroCoGateway(Client(handler)).InquireAsync(new BillerInquiryRequest("S", new Dictionary<string, string> { ["meter_number"] = "0001234" }), default);

        Assert.False(response.Found);
    }

    [Fact]
    public async Task AquaCo_Inquiry_ReadsTheAmountDueFromXml()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "<InquiryResponse><Code>00</Code><AmountDue>250.00</AmountDue></InquiryResponse>", "text/xml");

        var response = await new AquaCoGateway(Client(handler)).InquireAsync(new BillerInquiryRequest("S", new Dictionary<string, string> { ["account_number"] = "998877" }), default);

        Assert.True(response.Found);
        Assert.Equal(250m, response.AmountDue);
        Assert.Contains("<Account>998877</Account>", handler.RequestBody);
    }

    [Fact]
    public async Task TopUpNet_Inquiry_IsNotSupported() =>
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            new TopUpNetGateway(Client(new StubHandler(HttpStatusCode.OK, "{}")), "http://x").InquireAsync(new BillerInquiryRequest("S", new Dictionary<string, string>()), default));

    // ---------- Factory (hard case 8: a new biller is only a new adapter) ----------

    [Fact]
    public void Factory_FindsEachGatewayByBillerCode_IgnoringCase()
    {
        var factory = new BillerGatewayFactory([
            new ElectroCoGateway(Client(new StubHandler(HttpStatusCode.OK, "{}"))),
            new AquaCoGateway(Client(new StubHandler(HttpStatusCode.OK, "")))]);

        Assert.Equal("ELECTROCO", factory.Get("electroco").BillerCode);
        Assert.Equal("AQUACO", factory.Get("AquaCo").BillerCode);
        Assert.Throws<KeyNotFoundException>(() => factory.Get("NOPE"));
    }
}
