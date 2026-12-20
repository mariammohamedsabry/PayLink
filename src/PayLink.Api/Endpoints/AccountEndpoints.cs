using PayLink.Application.Accounts;
using PayLink.Application.Audit;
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

        customers.MapPost("/{userId:long}/top-ups", (long userId, TopUpBody body, WalletTopUpService service, AuditActor audit, CancellationToken ct) =>
            ApiErrors.Try(async () =>
            {
                // FR-25: the top-up is audited as done by the customer, or by the agent who took the cash.
                audit.Set(body.AgentUserId is null ? $"customer:{userId}" : $"agent:{body.AgentUserId}");
                return Results.Ok(await service.TopUpAsync(new TopUpRequest(userId, body.Amount, body.Method, body.AgentUserId), ct));
            }))
            .WithSummary("Top up the wallet with a simulated card or agent cash (FR-4)");

        app.MapPost("/api/admin/agents", (RegisterCustomerRequest body, CustomerRegistrationService service,
            HttpContext context, IConfiguration configuration, CancellationToken ct) =>
            ApiErrors.AdminTry(context, configuration, async () =>
            {
                var result = await service.RegisterAgentAsync(new RegistrationRequest(body.FullName, body.PhoneNumber, body.Password, body.Email), ct);
                return Results.Created($"/api/customers/{result.UserId}/wallet", result);
            }))
            .WithTags("Administration")
            .WithSummary("Register an agent with a wallet; payments made at the agent's terminal earn commission (FR-17)");

        var admin = app.MapGroup("/api/admin/customers").WithTags("Administration");

        admin.MapPost("/{userId:long}/upgrade-to-verified", (long userId, CustomerProfileService service,
            HttpContext context, IConfiguration configuration, CancellationToken ct) =>
            ApiErrors.AdminTry(context, configuration, async () =>
            {
                var (actor, reason) = AuditHeaders.Read(context);
                return Results.Ok(await service.UpgradeToVerifiedAsync(userId, actor, reason, ct));
            }))
            .WithSummary("Raise a customer to the verified level and the higher daily limit (FR-2)");

        admin.MapPost("/{userId:long}/block", (long userId, CustomerProfileService service,
            HttpContext context, IConfiguration configuration, CancellationToken ct) =>
            ApiErrors.AdminTry(context, configuration, async () =>
            {
                var (actor, reason) = AuditHeaders.Read(context);
                return Results.Ok(await service.BlockAsync(userId, actor, reason, ct));
            }))
            .WithSummary("Support: block an account; its payments are rejected until it is unblocked (FR-21)");

        admin.MapPost("/{userId:long}/unblock", (long userId, CustomerProfileService service,
            HttpContext context, IConfiguration configuration, CancellationToken ct) =>
            ApiErrors.AdminTry(context, configuration, async () =>
            {
                var (actor, reason) = AuditHeaders.Read(context);
                return Results.Ok(await service.UnblockAsync(userId, actor, reason, ct));
            }))
            .WithSummary("Support: unblock an account (FR-21)");

        return app;
    }
}
