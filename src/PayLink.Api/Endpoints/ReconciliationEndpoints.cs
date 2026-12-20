using PayLink.Application.Abstractions;
using PayLink.Application.Messaging;
using PayLink.Application.Payments;
using PayLink.Application.Reconciliation;

namespace PayLink.Api.Endpoints;

public sealed record RunReconciliationBody(string BillerCode, DateOnly Date);

public static class ReconciliationEndpoints
{
    public static WebApplication MapReconciliationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/admin/reconciliation").WithTags("Reconciliation");

        // The comparison runs in the worker service. This endpoint only sends the request and answers 202 Accepted;
        // the report appears under /runs when the worker has finished.
        group.MapPost("/run", (RunReconciliationBody body, BillerReportingSources sources, IMessagePublisher publisher,
            TimeProvider clock, HttpContext context, IConfiguration configuration, CancellationToken ct) =>
            ApiErrors.AdminTry(context, configuration, async () =>
            {
                sources.Get(body.BillerCode); // an unknown biller is answered here with 404, not lost in the queue
                await publisher.PublishAsync(EventRoutingKeys.ReconciliationRequested,
                    EventJson.Serialize(new ReconciliationRequested(body.BillerCode, body.Date, clock.GetUtcNow().UtcDateTime)), ct);
                return Results.Accepted(value: new { status = "requested", billerCode = body.BillerCode, date = body.Date, report = "/api/admin/reconciliation/runs" });
            }))
            .WithSummary("Ask the worker service to compare one day of payments with the biller's settlement file (FR-26); the report is read from /runs");

        group.MapGet("/runs", (ReconciliationQueryService service, HttpContext context, IConfiguration configuration, CancellationToken ct) =>
            ApiErrors.AdminTry(context, configuration, async () => Results.Ok(await service.ListAsync(ct))))
            .WithSummary("Recent reconciliation runs with their differences");

        group.MapGet("/runs/{runId:long}", (long runId, ReconciliationQueryService service,
            HttpContext context, IConfiguration configuration, CancellationToken ct) =>
            ApiErrors.AdminTry(context, configuration, async () =>
            {
                var run = await service.GetAsync(runId, ct);
                return run is null ? Results.NotFound() : Results.Ok(run);
            }))
            .WithSummary("One reconciliation run with its differences");

        return app;
    }
}
