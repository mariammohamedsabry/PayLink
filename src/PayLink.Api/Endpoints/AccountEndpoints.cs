using PayLink.Application.Accounts;
using PayLink.Application.Wallet;
using PayLink.Domain.Wallet;

namespace PayLink.Api.Endpoints;

public sealed record RegisterCustomerRequest(string FullName, string PhoneNumber, string Password, string? Email);

public sealed record TopUpBody(decimal Amount, TopUpMethod Method, long? AgentUserId);

public static class AccountEndpoints
{
    public static WebApplication MapAccountEndpoints(this WebApplication app)
    {
        var customers = app.MapGroup("/api/customers").WithTags("Accounts and Wallet");

        customers.MapPost("/", (RegisterCustomerRequest body, CustomerRegistrationService service, CancellationToken ct) =>
            ApiErrors.Try(async () =>
            {
                var result = await service.RegisterAsync(new RegistrationRequest(body.FullName, body.PhoneNumber, body.Password, body.Email), ct);
                return Results.Created($"/api/customers/{result.UserId}/wallet", result);
            }))
            .WithSummary("Register a customer (basic verification level) and open the wallet (FR-1)");

        customers.MapGet("/{userId:long}/wallet", (long userId, WalletQueryService service, CancellationToken ct) =>
            ApiErrors.Try(async () => Results.Ok(await service.GetBalanceAsync(userId, ct))))
            .WithSummary("Available and held balance (FR-3)");

        customers.MapGet("/{userId:long}/wallet/history", (long userId, WalletQueryService service, CancellationToken ct) =>
            ApiErrors.Try(async () => Results.Ok(await service.GetHistoryAsync(userId, ct))))
            .WithSummary("Ledger entries of the wallet, newest first (FR-3, FR-5)");

        customers.MapPost("/{userId:long}/top-ups", (long userId, TopUpBody body, WalletTopUpService service, CancellationToken ct) =>
            ApiErrors.Try(async () =>
                Results.Ok(await service.TopUpAsync(new TopUpRequest(userId, body.Amount, body.Method, body.AgentUserId), ct))))
            .WithSummary("Top up the wallet with a simulated card or agent cash (FR-4)");

        app.MapGroup("/api/admin/customers").WithTags("Administration")
            .MapPost("/{userId:long}/upgrade-to-verified", (long userId, CustomerProfileService service,
                HttpContext context, IConfiguration configuration, CancellationToken ct) =>
            {
                var denied = BillerCatalogEndpoints.CheckAdmin(context, configuration);
                if (denied is not null) return Task.FromResult(denied);
                return ApiErrors.Try(async () => Results.Ok(await service.UpgradeToVerifiedAsync(userId, ct)));
            })
            .WithSummary("Raise a customer to the verified level and the higher daily limit (FR-2)");

        return app;
    }
}
