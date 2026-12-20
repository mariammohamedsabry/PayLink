using PayLink.Application.Reconciliation;

namespace PayLink.Api.Endpoints;

public sealed record RunReconciliationBody(string BillerCode, DateOnly Date);

public static class ReconciliationEndpoints
{
    public static WebApplication MapReconciliationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/admin/reconciliation").WithTags("Reconciliation");

        group.MapPost("/run", (RunReconciliationBody body, ReconciliationService service,
            HttpContext context, IConfiguration configuration, CancellationToken ct) =>
            ApiErrors.AdminTry(context, configuration, async () =>
                Results.Ok(ReconciliationQueryService.ToView(await service.RunAsync(body.BillerCode, body.Date, ct)))))
            .WithSummary("Compare one day of payments with the biller's settlement file and report the differences (FR-26)");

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
