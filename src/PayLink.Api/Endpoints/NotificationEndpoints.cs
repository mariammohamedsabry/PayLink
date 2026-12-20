using PayLink.Application.Abstractions;
using PayLink.Application.Messaging;
using PayLink.Application.Notifications;
using PayLink.Domain.Notifications;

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
        // The messages are delivered by the worker service, so the request travels there as an event.
        app.MapPost("/api/admin/simulate/provider-outage", (ProviderOutageBody body, IMessagePublisher publisher,
            HttpContext context, IConfiguration configuration, CancellationToken ct) =>
            ApiErrors.AdminTry(context, configuration, async () =>
            {
                await publisher.PublishAsync(EventRoutingKeys.ProviderOutageRequested,
                    EventJson.Serialize(new ProviderOutageRequested(body.Channel.ToString(), body.Down)), ct);
                return Results.Accepted(value: new { channel = body.Channel, down = body.Down, status = "requested" });
            }))
            .WithTags("Administration")
            .WithSummary("Simulate a notification provider outage (hard case 5); applied by the worker service");

        return app;
    }
}
