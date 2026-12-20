namespace PayLink.Api.Endpoints;

internal static class AuditHeaders
{
    // FR-25: until the API has real sign-in, an administrative call says who it is and why in two headers.
    public static (string Actor, string Reason) Read(HttpContext context)
    {
        var actor = context.Request.Headers["X-Actor"].ToString();
        var reason = context.Request.Headers["X-Reason"].ToString();
        if (string.IsNullOrWhiteSpace(actor) || string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Send the X-Actor header (who is doing this) and the X-Reason header (why).");
        return (actor, reason);
    }
}
