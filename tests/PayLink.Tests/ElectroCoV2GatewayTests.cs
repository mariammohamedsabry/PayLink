using System.Net;
using System.Security.Cryptography;
using System.Text;
using PayLink.Application.Payments;
using PayLink.Infrastructure.Billers;

namespace PayLink.Tests;

// The ElectroCo API v2 change request: new field names, piasters instead of pounds, signed requests.
public class ElectroCoV2GatewayTests
{
    private const string Secret = "test-secret";

    private sealed class RecordingHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            RequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static ElectroCoV2Gateway Gateway(RecordingHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://electroco.test/") }, Secret);

    private static string Expected(string value) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static BillerPaymentRequest Request(decimal amount = 350m) =>
        new("PL-ABC123", "ELECTRICITY", new Dictionary<string, string> { ["meter_number"] = "1234567" }, amount);

    [Fact]
    public async Task Payment_UsesTheNewFieldNames_PiastersAndASignature()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"result":"PAID","transactionId":"EC2-1"}""");

        var response = await Gateway(handler).PayAsync(Request(350.50m), default);

        Assert.Equal(BillerOutcome.Confirmed, response.Outcome);
        Assert.Equal("/electroco/v2/payments", handler.Request!.RequestUri!.AbsolutePath);
        Assert.Contains("\"paymentReference\":\"PL-ABC123\"", handler.RequestBody);
        Assert.Contains("\"meterNo\":\"1234567\"", handler.RequestBody);
        Assert.Contains("\"amountPiasters\":35050", handler.RequestBody);
        Assert.Equal(Expected("PL-ABC123|1234567|35050"), handler.Request.Headers.GetValues("X-Signature").Single());
    }

    [Fact]
    public async Task RejectedPayment_IsRefusedWithTheBillersReason()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"result":"REJECTED","reasonCode":"EL2-404","reasonText":"Meter number not found"}""");

        var response = await Gateway(handler).PayAsync(Request(), default);

        Assert.Equal(BillerOutcome.Refused, response.Outcome);
        Assert.Equal("EL2-404", response.ErrorCode);
        Assert.Equal("Meter number not found", response.Message);
    }

    [Fact]
    public async Task ServerErrorOrBadSignature_Throws_SoThePaymentBecomesUnknown()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Gateway(new RecordingHandler(HttpStatusCode.InternalServerError, "")).PayAsync(Request(), default));
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Gateway(new RecordingHandler(HttpStatusCode.Unauthorized, """{"error":"Invalid signature"}""")).PayAsync(Request(), default));
    }

    [Fact]
    public async Task MissingMeterNumber_IsRefusedWithoutCallingTheBiller()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, "{}");

        var response = await Gateway(handler).PayAsync(
            new BillerPaymentRequest("PL-1", "ELECTRICITY", new Dictionary<string, string>(), 100m), default);

        Assert.Equal(BillerOutcome.Refused, response.Outcome);
        Assert.True(handler.Request is null);
    }

    [Fact]
    public async Task Inquiry_ConvertsPiastersBackToPounds_AndSignsTheMeterNumber()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"meterNo":"1234567","amountDuePiasters":23600}""");

        var response = await Gateway(handler).InquireAsync(
            new BillerInquiryRequest("ELECTRICITY", new Dictionary<string, string> { ["meter_number"] = "1234567" }), default);

        Assert.True(response.Found);
        Assert.Equal(236m, response.AmountDue);
        Assert.Equal("/electroco/v2/bills/1234567", handler.Request!.RequestUri!.AbsolutePath);
        Assert.Equal(Expected("1234567"), handler.Request.Headers.GetValues("X-Signature").Single());
    }

    [Fact]
    public async Task Inquiry_WhenThereIsNoBill_IsNotFound()
    {
        var response = await Gateway(new RecordingHandler(HttpStatusCode.NotFound, "{}")).InquireAsync(
            new BillerInquiryRequest("ELECTRICITY", new Dictionary<string, string> { ["meter_number"] = "0001234" }), default);

        Assert.False(response.Found);
    }

    [Fact]
    public async Task FindPayment_ReadsPiastersAndReturnsNullWhenUnknown()
    {
        var found = await Gateway(new RecordingHandler(HttpStatusCode.OK,
            """{"paymentReference":"PL-1","amountPiasters":10050,"receivedAt":"2026-12-20T10:00:00Z"}""")).FindPaymentAsync("PL-1", default);
        var missing = await Gateway(new RecordingHandler(HttpStatusCode.NotFound, "")).FindPaymentAsync("PL-2", default);

        Assert.Equal("PL-1", found!.Reference);
        Assert.Equal(100.50m, found.Amount);
        Assert.True(missing is null);
    }

    [Fact]
    public async Task Settlement_ListsTheDaysPayments()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK,
            """[{"paymentReference":"PL-1","amountPiasters":10000,"receivedAt":"2026-12-20T10:00:00Z"},{"paymentReference":"PL-2","amountPiasters":2500,"receivedAt":"2026-12-20T11:00:00Z"}]""");

        var list = await Gateway(handler).GetSettlementAsync(new DateOnly(2026, 12, 20), default);

        Assert.Equal(2, list.Count);
        Assert.Equal(25m, list[1].Amount);
        Assert.Equal("/electroco/v2/settlement", handler.Request!.RequestUri!.AbsolutePath);
        Assert.Equal(Expected("2026-12-20"), handler.Request.Headers.GetValues("X-Signature").Single());
    }
}
