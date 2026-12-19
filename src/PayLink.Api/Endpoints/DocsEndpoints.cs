namespace PayLink.Api.Endpoints;

public static class DocsEndpoints
{
    private const string Page = """
        <!doctype html>
        <html>
        <head>
          <meta charset="utf-8" />
          <title>PayLink API</title>
          <link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/swagger-ui-dist@5.17.14/swagger-ui.css" />
        </head>
        <body>
          <div id="swagger-ui"></div>
          <script src="https://cdn.jsdelivr.net/npm/swagger-ui-dist@5.17.14/swagger-ui-bundle.js"></script>
          <script>window.ui = SwaggerUIBundle({ url: "/openapi/v1.json", dom_id: "#swagger-ui" });</script>
        </body>
        </html>
        """;

    // The OpenAPI document is generated from the endpoints at /openapi/v1.json; /docs shows it in Swagger UI.
    public static WebApplication MapDocsEndpoints(this WebApplication app)
    {
        app.MapOpenApi();
        app.MapGet("/docs", () => Results.Content(Page, "text/html")).ExcludeFromDescription();
        return app;
    }
}
