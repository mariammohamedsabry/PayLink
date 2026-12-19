using PayLink.Application.Notifications;
using PayLink.Domain.Notifications;
using PayLink.Infrastructure.Notifications;

namespace PayLink.Api.Endpoints;

public sealed record ProviderOutageBody(NotificationChannel Channel, bool Down);

public static class NotificationEndpoints
{
    public static WebApplication MapNotificationEndpoints(this WebApplication app)
    {
        app.MapGet("/api/customers/{userId:long}/notifications", (long userId, NotificationQueryService service, CancellationToken ct) =>
            ApiErrors.Try(async () => Results.Ok(await service.ListAsync(userId, ct))))
            .WithTags("Notifications")
            .WithSummary("Messages sent to the customer with their delivery status: Pending, Sent or Undelivered (FR-22, FR-23)");

        // For tests and the demo: switch a simulated provider (SMS, push, email) down or up again.
        app.MapPost("/api/admin/simulate/provider-outage", (ProviderOutageBody body, SimulatedProviders providers,
            HttpContext context, IConfiguration configuration) =>
            ApiErrors.AdminTry(context, configuration, () =>
            {
                providers.SetDown(body.Channel, body.Down);
                return Task.FromResult(Results.Ok(new { channel = body.Channel, down = providers.IsDown(body.Channel) }));
            }))
            .WithTags("Administration")
            .WithSummary("Simulate a notification provider outage (hard case 5)");

        return app;
    }
}
