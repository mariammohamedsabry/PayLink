using Microsoft.EntityFrameworkCore;
using PayLink.Infrastructure;
using PayLink.Infrastructure.Billers;
using PayLink.Infrastructure.Persistence;
using System.Text.Json.Serialization;
using PayLink.Api;
using PayLink.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("PayLink")
    ?? throw new InvalidOperationException("Connection string 'PayLink' is not configured. Set ConnectionStrings__PayLink.");
builder.Services.AddInfrastructure(connectionString);

// Biller integrations (adapters). Defaults match a local run; docker compose overrides them with Billers__* variables.
builder.Services.AddBillerGateways(new BillerEndpoints(
    builder.Configuration["Billers:ElectroCo:BaseUrl"] ?? "http://localhost:5100",
    builder.Configuration["Billers:AquaCo:BaseUrl"] ?? "http://localhost:5100",
    builder.Configuration["Billers:TopUpNet:BaseUrl"] ?? "http://localhost:5100",
    builder.Configuration["Billers:TopUpNet:CallbackUrl"] ?? "http://localhost:8080/api/callbacks/topupnet"));

builder.Services.AddPaymentProcessing(builder.Configuration);

// Enums travel as readable text ("Live", "AgentCash") instead of numbers.
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();

var app = builder.Build();

// Applies stored migrations on startup; on a fresh server it also creates the database.
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<PayLinkDbContext>().Database.Migrate();
}

app.MapBillerCatalogEndpoints();
app.MapAccountEndpoints();
app.MapPaymentEndpoints();
app.MapCallbackEndpoints();
app.MapNotificationEndpoints();
app.MapDocsEndpoints();

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

app.MapGet("/health/db", async (PayLinkDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct)
        ? Results.Ok(new { status = "healthy", database = "reachable" })
        : Results.Json(new { status = "unhealthy", database = "unreachable" }, statusCode: StatusCodes.Status503ServiceUnavailable));

app.Run();

// Makes the entry point visible to integration tests (WebApplicationFactory).
public partial class Program
{
}
