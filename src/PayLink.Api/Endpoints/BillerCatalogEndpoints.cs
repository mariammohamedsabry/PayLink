using System.Security.Cryptography;
using System.Text;
using PayLink.Application.BillerCatalog;

namespace PayLink.Api.Endpoints;

public static class BillerCatalogEndpoints
{
    public static WebApplication MapBillerCatalogEndpoints(this WebApplication app)
    {
        var publicGroup = app.MapGroup("/api/catalog").WithTags("Biller Catalog");
        publicGroup.MapGet("/billers", async (BillerCatalogService service, CancellationToken ct) =>
            Results.Ok(await service.GetActiveCatalogAsync(ct)));
        publicGroup.MapGet("/services/{serviceId:long}", async (long serviceId, BillerCatalogService service, CancellationToken ct) =>
        {
            var result = await service.GetActiveServiceAsync(serviceId, ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        });

        var adminGroup = app.MapGroup("/api/admin/catalog").WithTags("Biller Catalog Administration");
        adminGroup.MapPost("/billers", async (BillerWriteRequest request, BillerCatalogService service,
            HttpContext context, IConfiguration configuration, CancellationToken ct) =>
        {
            var access = CheckAdmin(context, configuration);
            if (access is not null) return access;
            try
            {
                var created = await service.CreateBillerAsync(request, ct);
                return Results.Created($"/api/catalog/billers/{created.BillerId}", created);
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
        });

        adminGroup.MapPut("/billers/{billerId:long}", async (long billerId, BillerWriteRequest request,
            BillerCatalogService service, HttpContext context, IConfiguration configuration, CancellationToken ct) =>
        {
            var access = CheckAdmin(context, configuration);
            if (access is not null) return access;
            try
            {
                var updated = await service.UpdateBillerAsync(billerId, request, ct);
                return updated is null ? Results.NotFound() : Results.Ok(updated);
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });

        adminGroup.MapPatch("/billers/{billerId:long}/active", async (long billerId, SetActiveRequest request,
            BillerCatalogService service, HttpContext context, IConfiguration configuration, CancellationToken ct) =>
        {
            var access = CheckAdmin(context, configuration);
            if (access is not null) return access;
            var updated = await service.SetBillerActiveAsync(billerId, request.IsActive, ct);
            return updated ? Results.NoContent() : Results.NotFound();
        });

        adminGroup.MapPost("/billers/{billerId:long}/services", async (long billerId, ServiceWriteRequest request,
            BillerCatalogService service, HttpContext context, IConfiguration configuration, CancellationToken ct) =>
        {
            var access = CheckAdmin(context, configuration);
            if (access is not null) return access;
            try
            {
                var created = await service.CreateServiceAsync(billerId, request, ct);
                return Results.Created($"/api/catalog/services/{created.ServiceId}", created);
            }
            catch (KeyNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
        });

        adminGroup.MapPut("/services/{serviceId:long}", async (long serviceId, ServiceWriteRequest request,
            BillerCatalogService service, HttpContext context, IConfiguration configuration, CancellationToken ct) =>
        {
            var access = CheckAdmin(context, configuration);
            if (access is not null) return access;
            try
            {
                var updated = await service.UpdateServiceAsync(serviceId, request, ct);
                return updated is null ? Results.NotFound() : Results.Ok(updated);
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });

        adminGroup.MapPatch("/services/{serviceId:long}/active", async (long serviceId, SetActiveRequest request,
            BillerCatalogService service, HttpContext context, IConfiguration configuration, CancellationToken ct) =>
        {
            var access = CheckAdmin(context, configuration);
            if (access is not null) return access;
            var updated = await service.SetServiceActiveAsync(serviceId, request.IsActive, ct);
            return updated ? Results.NoContent() : Results.NotFound();
        });

        return app;
    }

    internal static IResult? CheckAdmin(HttpContext context, IConfiguration configuration)
    {
        var configuredKey = configuration["BillerCatalog:AdminApiKey"];
        if (string.IsNullOrWhiteSpace(configuredKey))
            return Results.Problem(
                title: "Catalog administration is not configured",
                detail: "Set BillerCatalog__AdminApiKey in the API environment before using administration endpoints.",
                statusCode: StatusCodes.Status503ServiceUnavailable);

        if (!context.Request.Headers.TryGetValue("X-Admin-Key", out var suppliedKey))
            return Results.Unauthorized();

        var expectedBytes = Encoding.UTF8.GetBytes(configuredKey);
        var suppliedBytes = Encoding.UTF8.GetBytes(suppliedKey.ToString());
        return expectedBytes.Length == suppliedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes)
            ? null
            : Results.Unauthorized();
    }
}
