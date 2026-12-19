using System.Globalization;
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

// ---------- settlement (what each biller says it received; used by reconciliation) ----------
foreach (var name in MockState.Billers)
{
    var biller = name;
    app.MapGet($"/{biller}/settlement", (MockState state) => Results.Ok(state.Settlement(biller)));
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
public sealed record TopUpRequest(string Reference, string PhoneNumber, decimal Amount, string CallbackUrl);
public sealed record TopUpCallback(string Reference, string Status, string? Reason);
