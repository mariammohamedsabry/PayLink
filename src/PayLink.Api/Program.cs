using Microsoft.EntityFrameworkCore;
using PayLink.Infrastructure;
using PayLink.Infrastructure.Persistence;
using PayLink.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("PayLink")
    ?? throw new InvalidOperationException("Connection string 'PayLink' is not configured. Set ConnectionStrings__PayLink.");
builder.Services.AddInfrastructure(connectionString);

var app = builder.Build();

// Applies stored migrations on startup; on a fresh server it also creates the database.
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<PayLinkDbContext>().Database.Migrate();
}

app.MapBillerCatalogEndpoints();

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
