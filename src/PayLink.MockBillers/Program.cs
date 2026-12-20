using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using PayLink.MockBillers;

// Three mock billers in one small server, each with the protocol from the brief (section 2.4):
//   ElectroCo: REST/JSON, fast, confirmed immediately
//   AquaCo:    SOAP-style XML over HTTP, slower, rejects payments above the bill
//   TopUpNet:  REST/JSON, asynchronous: replies "accepted", then calls the callback URL later
// Every biller can be told to fail on purpose: POST /admin/{biller}/mode  {"mode":"slow","delaySeconds":12}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<MockState>();
builder.Services.AddHttpClient();
var callbackSecret = builder.Configuration["CallbackSecret"] ?? "dev-callback-secret";
var electroSecret = builder.Configuration["ElectroCoSecret"] ?? "dev-electroco-secret";

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

// ---------- control ----------
app.MapPost("/admin/{biller}/mode", (string biller, ModeRequest body, MockState state) =>
{
    biller = biller.ToLowerInvariant();
    if (!MockState.Billers.Contains(biller)) return Results.BadRequest(new { error = "Unknown biller." });
    if (!MockState.Modes.Contains(body.Mode)) return Results.BadRequest(new { error = $"Mode must be one of: {string.Join(", ", MockState.Modes)}." });

    state.Set(biller, body.Mode, body.DelaySeconds is null ? null : TimeSpan.FromSeconds(body.DelaySeconds.Value));
    return Results.Ok(state.Get(biller));
});

app.MapPost("/admin/reset", (MockState state) =>
{
    state.Reset();
    return Results.Ok(new { status = "reset" });
});

// ---------- settlement (what each biller says it received; used by reconciliation and the Unknown re-query) ----------
foreach (var name in MockState.Billers)
{
    var biller = name;

    // The day's settlement file; without ?date= it lists everything received so far.
    app.MapGet($"/{biller}/settlement", (string? date, MockState state) =>
        Results.Ok(state.Settlement(biller).Where(r => date is null || r.AtUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == date)));

    // "Do you have this payment?" Used when PayLink asks again about a payment that timed out.
    app.MapGet($"/{biller}/payments/{{reference}}", (string reference, MockState state) =>
        state.Settlement(biller).FirstOrDefault(r => r.Reference == reference) is { } record ? Results.Ok(record) : Results.NotFound());
}

// ---------- ElectroCo ----------
app.MapGet("/electroco/bills/{meter}", (string meter, MockState state) =>
{
    var behaviour = state.Get("electroco");
    if (behaviour.Mode == "down") return Results.StatusCode(StatusCodes.Status500InternalServerError);
    return MockState.ElectroHasBill(meter)
        ? Results.Ok(new { meterNumber = meter, amountDue = MockState.ElectroBillDue(meter) })
        : Results.NotFound(new { errorCode = "EL-404", message = "Meter number not found" });
});

app.MapPost("/electroco/payments", async (ElectroPaymentRequest request, MockState state) =>
{
    var behaviour = state.Get("electroco");

    // The delay ignores the caller's cancellation on purpose: a slow biller still receives the payment
    // even if PayLink has already given up waiting (hard case 2).
    if (behaviour.Delay > TimeSpan.Zero) await Task.Delay(behaviour.Delay);

    if (behaviour.Mode == "down") return Results.StatusCode(StatusCodes.Status500InternalServerError);
    if (behaviour.Mode == "refuse")
        return Results.Json(new { status = "rejected", errorCode = "EL-404", message = "Meter number not found" },
            statusCode: StatusCodes.Status422UnprocessableEntity);

    state.RecordPayment("electroco", request.Reference, request.Amount);
    return Results.Ok(new { status = "paid", transactionId = "EC-" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant() });
});

// ---------- ElectroCo API v2: other field names, amounts in piasters, every request signed (HMAC-SHA256) ----------
string Sign(string value) =>
    Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(electroSecret), Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

bool HasValidSignature(HttpRequest http, string signedValue) =>
    http.Headers.TryGetValue("X-Signature", out var supplied) &&
    CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied.ToString()), Encoding.UTF8.GetBytes(Sign(signedValue)));

app.MapPost("/electroco/v2/payments", async (HttpRequest http, ElectroPaymentV2Request request, MockState state) =>
{
    if (!HasValidSignature(http, $"{request.PaymentReference}|{request.MeterNo}|{request.AmountPiasters}"))
        return Results.Json(new { error = "Invalid signature" }, statusCode: StatusCodes.Status401Unauthorized);

    var behaviour = state.Get("electroco");
    if (behaviour.Delay > TimeSpan.Zero) await Task.Delay(behaviour.Delay);

    if (behaviour.Mode == "down") return Results.StatusCode(StatusCodes.Status500InternalServerError);
    if (behaviour.Mode == "refuse")
        return Results.Ok(new { result = "REJECTED", reasonCode = "EL2-404", reasonText = "Meter number not found" });

    state.RecordPayment("electroco", request.PaymentReference, request.AmountPiasters / 100m);
    return Results.Ok(new { result = "PAID", transactionId = "EC2-" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant() });
});

app.MapGet("/electroco/v2/bills/{meter}", (HttpRequest http, string meter, MockState state) =>
{
    if (!HasValidSignature(http, meter)) return Results.Json(new { error = "Invalid signature" }, statusCode: StatusCodes.Status401Unauthorized);
    if (state.Get("electroco").Mode == "down") return Results.StatusCode(StatusCodes.Status500InternalServerError);

    return MockState.ElectroHasBill(meter)
        ? Results.Ok(new { meterNo = meter, amountDuePiasters = (long)(MockState.ElectroBillDue(meter) * 100m) })
        : Results.NotFound(new { errorCode = "EL2-404" });
});

app.MapGet("/electroco/v2/payments/{reference}", (HttpRequest http, string reference, MockState state) =>
{
    if (!HasValidSignature(http, reference)) return Results.Json(new { error = "Invalid signature" }, statusCode: StatusCodes.Status401Unauthorized);

    return state.Settlement("electroco").FirstOrDefault(r => r.Reference == reference) is { } record
        ? Results.Ok(new { paymentReference = record.Reference, amountPiasters = (long)(record.Amount * 100m), receivedAt = record.AtUtc })
        : Results.NotFound();
});

app.MapGet("/electroco/v2/settlement", (HttpRequest http, string date, MockState state) =>
{
    if (!HasValidSignature(http, date)) return Results.Json(new { error = "Invalid signature" }, statusCode: StatusCodes.Status401Unauthorized);

    return Results.Ok(state.Settlement("electroco")
        .Where(r => r.AtUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == date)
        .Select(r => new { paymentReference = r.Reference, amountPiasters = (long)(r.Amount * 100m), receivedAt = r.AtUtc }));
});

// ---------- AquaCo ----------
app.MapPost("/aquaco/inquiry", async (HttpRequest http, MockState state) =>
{
    if (state.Get("aquaco").Mode == "down") return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    var document = await XDocument.LoadAsync(http.Body, LoadOptions.None, http.HttpContext.RequestAborted);
    var account = document.Root?.Element("Account")?.Value ?? "";
    var xml = new XDocument(new XElement("InquiryResponse",
        new XElement("Code", "00"),
        new XElement("AmountDue", state.AquaBillDue(account).ToString("F2", CultureInfo.InvariantCulture)))).ToString();
    return Results.Content(xml, "text/xml");
});

app.MapPost("/aquaco/payments", async (HttpRequest http, MockState state) =>
{
    var behaviour = state.Get("aquaco");
    XDocument document;
    try
    {
        document = await XDocument.LoadAsync(http.Body, LoadOptions.None, http.HttpContext.RequestAborted);
    }
    catch (Exception)
    {
        return Results.Content(AquaResponse("E100", "Malformed request"), "text/xml");
    }

    var reference = document.Root?.Element("Ref")?.Value ?? "";
    var account = document.Root?.Element("Account")?.Value ?? "";
    var amountText = document.Root?.Element("Amount")?.Value ?? "";
    if (!decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
        return Results.Content(AquaResponse("E100", "Invalid amount"), "text/xml");

    if (behaviour.Delay > TimeSpan.Zero) await Task.Delay(behaviour.Delay);

    if (behaviour.Mode == "down") return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    if (behaviour.Mode == "refuse") return Results.Content(AquaResponse("E102", "Account suspended"), "text/xml");
    if (amount > state.AquaBillDue(account)) return Results.Content(AquaResponse("E201", "Amount is above the bill"), "text/xml");

    state.RecordPayment("aquaco", reference, amount);
    return Results.Content(AquaResponse("00", "OK"), "text/xml");
});

// ---------- TopUpNet ----------
app.MapPost("/topupnet/topups", (TopUpRequest request, MockState state, IHttpClientFactory httpClients) =>
{
    var behaviour = state.Get("topupnet");
    if (behaviour.Mode == "down") return Results.StatusCode(StatusCodes.Status500InternalServerError);
    if (behaviour.Mode == "refuse")
        return Results.Json(new { status = "rejected", errorCode = "TN-12", message = "Number not supported" },
            statusCode: StatusCodes.Status422UnprocessableEntity);

    // Reply "accepted" now; report the real result to the callback URL later.
    _ = Task.Run(async () =>
    {
        await Task.Delay(behaviour.Delay);
        var succeeded = behaviour.Mode != "fail-callback";
        if (succeeded) state.RecordPayment("topupnet", request.Reference, request.Amount);

        var callback = new TopUpCallback(request.Reference, succeeded ? "success" : "failed", succeeded ? null : "Operator declined the top-up");
        var attempts = behaviour.Mode == "duplicate-callback" ? 2 : 1;
        var client = httpClients.CreateClient();
        for (var i = 0; i < attempts; i++)
        {
            try
            {
                using var message = new HttpRequestMessage(HttpMethod.Post, request.CallbackUrl) { Content = JsonContent.Create(callback) };
                message.Headers.Add("X-Callback-Secret", callbackSecret);
                await client.SendAsync(message);
            }
            catch (Exception) { /* PayLink may be down; a real biller would retry later */ }
        }
    });

    return Results.Json(new { status = "accepted", reference = request.Reference }, statusCode: StatusCodes.Status202Accepted);
});

app.Run();

static string AquaResponse(string code, string message) =>
    new XDocument(new XElement("PayBillResponse", new XElement("Code", code), new XElement("Message", message))).ToString();

public sealed record ModeRequest(string Mode, double? DelaySeconds);
public sealed record ElectroPaymentRequest(string Reference, string MeterNumber, decimal Amount);
public sealed record ElectroPaymentV2Request(string PaymentReference, string MeterNo, long AmountPiasters);
public sealed record TopUpRequest(string Reference, string PhoneNumber, decimal Amount, string CallbackUrl);
public sealed record TopUpCallback(string Reference, string Status, string? Reason);
