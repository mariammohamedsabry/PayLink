using Microsoft.AspNetCore.Mvc;
using PayLink.Application.Audit;
using PayLink.Application.Payments;
using PayLink.Domain.Payments;

namespace PayLink.Api.Endpoints;

public sealed record InquiryBody(long ServiceId, Dictionary<string, string>? Inputs, decimal? Amount);

public sealed record PayBody(long ServiceId, decimal Amount, Dictionary<string, string>? Inputs, long? AgentUserId = null);

public sealed record BillerCallbackBody(string Reference, string Status, string? Reason);

public static class PaymentEndpoints
{
    public static WebApplication MapPaymentEndpoints(this WebApplication app)
    {
        app.MapPost("/api/payments/inquiry", (InquiryBody body, CustomerPaymentService service, CancellationToken ct) =>
            ApiErrors.Try(async () =>
                Results.Ok(await service.InquireAsync(body.ServiceId, ApiErrors.Inputs(body.Inputs), body.Amount, ct))))
            .WithTags("Payments")
            .WithSummary("Bill inquiry: the amount due, the PayLink fee and the total (FR-8)");

        var customers = app.MapGroup("/api/customers").WithTags("Payments");

        customers.MapPost("/{userId:long}/payments", (long userId, PayBody body,
            [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CustomerPaymentService service, AuditActor audit, CancellationToken ct) =>
            ApiErrors.Try(async () =>
            {
                // FR-25: the hold, charge and refund of this payment are audited as done by the customer, or by the agent.
                audit.Set(body.AgentUserId is null ? $"customer:{userId}" : $"agent:{body.AgentUserId}");
                var result = await service.PayAsync(userId, body.ServiceId, idempotencyKey, body.Amount, ApiErrors.Inputs(body.Inputs), body.AgentUserId, ct);
                return Results.Json(result, statusCode: StatusFor(result.Status));
            }))
            .WithSummary("Pay a bill from the wallet, optionally at an agent terminal; repeating the same Idempotency-Key returns the first result (FR-9, FR-10, FR-17)");

        customers.MapGet("/{userId:long}/payments", (long userId, CustomerPaymentService service, CancellationToken ct) =>
            ApiErrors.Try(async () => Results.Ok(await service.ListAsync(userId, ct))))
            .WithSummary("The customer's payments, newest first (FR-3)");

        customers.MapGet("/{userId:long}/payments/{reference}", (long userId, string reference, CustomerPaymentService service, CancellationToken ct) =>
            ApiErrors.Try(async () =>
            {
                var details = await service.GetAsync(reference, userId, ct);
                return details is null ? Results.NotFound() : Results.Ok(details);
            }))
            .WithSummary("One payment with its status history");

        // Support employees search a payment by reference and see its full history (FR-20).
        app.MapGet("/api/admin/payments/{reference}", (string reference, CustomerPaymentService service,
            HttpContext context, IConfiguration configuration, CancellationToken ct) =>
        {
            var denied = BillerCatalogEndpoints.CheckAdmin(context, configuration);
            if (denied is not null) return Task.FromResult(denied);
            return ApiErrors.Try(async () =>
            {
                var details = await service.GetAsync(reference, null, ct);
                return details is null ? Results.NotFound() : Results.Ok(details);
            });
        })
            .WithTags("Administration")
            .WithSummary("Support: find any payment by reference with its full history (FR-20)");

        return app;
    }

    // 200 done, 202 still being processed, 422 not paid (the money is back in the wallet or was never taken).
    private static int StatusFor(PaymentStatus status) => status switch
    {
        PaymentStatus.Completed => StatusCodes.Status200OK,
        PaymentStatus.Rejected or PaymentStatus.Failed or PaymentStatus.Refunded => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status202Accepted
    };
}
