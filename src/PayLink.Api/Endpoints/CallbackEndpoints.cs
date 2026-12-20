using System.Security.Cryptography;
using System.Text;
using PayLink.Application.Audit;
using PayLink.Application.Payments;

namespace PayLink.Api.Endpoints;

public static class CallbackEndpoints
{
    public static WebApplication MapCallbackEndpoints(this WebApplication app)
    {
        // TopUpNet reports the final result of an accepted top-up here, sometimes more than once (FR-14, hard case 6).
        app.MapPost("/api/callbacks/topupnet", (BillerCallbackBody body, PaymentService payments,
            HttpContext context, IConfiguration configuration, AuditActor audit, ILogger<Program> logger, CancellationToken ct) =>
            ApiErrors.Try(async () =>
            {
                if (!HasValidSecret(context, configuration)) return Results.Unauthorized();
                audit.Set("biller:topupnet"); // FR-25: the money movements of a callback are caused by the biller.

                var success = string.Equals(body.Status, "success", StringComparison.OrdinalIgnoreCase);
                var failure = string.Equals(body.Status, "failed", StringComparison.OrdinalIgnoreCase);
                if (!success && !failure) return Results.BadRequest(new { error = "Status must be 'success' or 'failed'." });

                var outcome = await payments.HandleBillerCallbackAsync(body.Reference, success, body.Reason, ct);
                switch (outcome)
                {
                    case CallbackOutcome.NotFound:
                        logger.LogWarning("TopUpNet callback for unknown payment {Reference}", body.Reference);
                        return Results.NotFound();
                    case CallbackOutcome.Ignored:
                        logger.LogInformation("Duplicate or late TopUpNet callback ignored for payment {Reference}", body.Reference);
                        return Results.Ok(new { result = "ignored" });
                    default:
                        return Results.Ok(new { result = "applied" });
                }
            }))
            .WithTags("Biller callbacks")
            .WithSummary("TopUpNet callback with the final result; a repeated callback is ignored and logged");

        return app;
    }

    // A shared secret keeps strangers from completing payments. Leave Billers:TopUpNet:CallbackSecret empty to disable the check.
    private static bool HasValidSecret(HttpContext context, IConfiguration configuration)
    {
        var expected = configuration["Billers:TopUpNet:CallbackSecret"];
        if (string.IsNullOrEmpty(expected)) return true;
        if (!context.Request.Headers.TryGetValue("X-Callback-Secret", out var supplied)) return false;

        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied.ToString());
        return expectedBytes.Length == suppliedBytes.Length && CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
    }
}
