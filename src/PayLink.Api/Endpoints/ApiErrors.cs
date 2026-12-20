using PayLink.Application.Messaging;
using PayLink.Application.Payments;

namespace PayLink.Api.Endpoints;

internal static class ApiErrors
{
    // One place that turns application exceptions into HTTP answers.
    public static async Task<IResult> Try(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
        catch (KeyNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
        catch (BillerUnavailableException ex) { return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status503ServiceUnavailable); }
        catch (MessageBusUnavailableException ex) { return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status503ServiceUnavailable); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
    }

    // Same as Try, for endpoints that only an administrator or support employee may call (X-Admin-Key header).
    public static Task<IResult> AdminTry(HttpContext context, IConfiguration configuration, Func<Task<IResult>> action)
    {
        var denied = BillerCatalogEndpoints.CheckAdmin(context, configuration);
        return denied is not null ? Task.FromResult(denied) : Try(action);
    }

    public static Dictionary<string, string> Inputs(IDictionary<string, string>? inputs) =>
        inputs is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(inputs, StringComparer.OrdinalIgnoreCase);
}
