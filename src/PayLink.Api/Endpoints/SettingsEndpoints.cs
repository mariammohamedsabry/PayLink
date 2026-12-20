using PayLink.Application.Settings;

namespace PayLink.Api.Endpoints;

public sealed record UpdateSettingBody(string Value);

public static class SettingsEndpoints
{
    public static WebApplication MapSettingsEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/admin/settings").WithTags("Administration");

        group.MapGet("/", (SettingsService service, HttpContext context, IConfiguration configuration, CancellationToken ct) =>
            ApiErrors.AdminTry(context, configuration, async () => Results.Ok(await service.ListAsync(ct))))
            .WithSummary("The editable fee and limit values with the value in force now (FR-24)");

        group.MapPut("/{key}", (string key, UpdateSettingBody body, SettingsService service,
            HttpContext context, IConfiguration configuration, CancellationToken ct) =>
            ApiErrors.AdminTry(context, configuration, async () =>
            {
                var (actor, reason) = AuditHeaders.Read(context);
                return Results.Ok(await service.UpdateAsync(key, body.Value, actor, reason, ct));
            }))
            .WithSummary("Change a fee or limit without redeploying; the next payment uses it. Needs X-Actor and X-Reason (FR-24, FR-25)");

        return app;
    }
}
