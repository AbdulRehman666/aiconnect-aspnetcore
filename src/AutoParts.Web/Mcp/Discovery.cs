// Publishes the shop's MCP Server Card and AI Catalog, so an app that opens the page, such as the TensorPass app,
// finds /api/mcp with no site-specific configuration. The documents follow SEP-2127 and the MCP Server Card schema,
// as discovery.mjs of AI Connect's Web Components example does.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AutoParts.Web.Mcp;

public static partial class Discovery
{
    public const string McpPath = "/api/mcp";
    public const string ServerCardPath = "/mcp/server-card";
    public const string AiCatalogPath = "/.well-known/ai-catalog.json";
    public const string ServerCardType = "application/mcp-server-card+json";
    public const string AiCatalogType = "application/ai-catalog+json";

    public const string ServerName = "autoparts";
    public const string ServerTitle = "Auto parts shop";
    public const string ServerVersion = "0.1.0";

    private const string ServerCardSchema = "https://static.modelcontextprotocol.io/schemas/v1/server-card.schema.json";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // A host is a name or an address with an optional port: no space, slash, @, ?, # or backslash, which would let a
    // forged Host header move the card's address to another path or another site.
    [GeneratedRegex(@"[\s/@?#\\]")]
    private static partial Regex UnsafeHostCharacter();

    public static IEndpointRouteBuilder MapDiscovery(this IEndpointRouteBuilder app)
    {
        app.MapMethods(ServerCardPath, AllMethods, (HttpContext context) =>
            Answer(context, ServerCardType, ServerCard(RequestOrigin(context.Request))));
        app.MapMethods(AiCatalogPath, AllMethods, (HttpContext context) =>
            Answer(context, AiCatalogType, AiCatalog()));
        return app;
    }

    private static readonly string[] AllMethods = ["GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS"];

    // The origin the card's full Streamable HTTP address is built from. It trusts Host and X-Forwarded-Proto as a
    // reverse proxy in front of the server sets them, and falls back to the local address for a missing or malformed
    // Host, so a forged header cannot point the card elsewhere.
    public static string RequestOrigin(HttpRequest request)
    {
        var forwarded = request.Headers["X-Forwarded-Proto"].ToString().Split(',')[0].Trim();
        var scheme = request.IsHttps || string.Equals(forwarded, "https", StringComparison.OrdinalIgnoreCase)
            ? "https"
            : "http";
        var host = request.Host.Value?.Trim() ?? string.Empty;
        if (host.Length > 0 && !UnsafeHostCharacter().IsMatch(host) &&
            Uri.TryCreate($"{scheme}://{host}", UriKind.Absolute, out var uri) &&
            uri.AbsolutePath == "/" && string.IsNullOrEmpty(uri.UserInfo) && uri.Host.Length > 0)
        {
            return uri.GetLeftPart(UriPartial.Authority);
        }

        return "http://localhost:5080";
    }

    public static JsonObject ServerCard(string origin) => new()
    {
        ["$schema"] = ServerCardSchema,
        ["name"] = ServerName,
        ["title"] = ServerTitle,
        ["version"] = ServerVersion,
        ["description"] = "Search the auto parts shop's catalog by part, vehicle and price, and read a part's stock.",
        ["remotes"] = new JsonArray(new JsonObject
        {
            ["type"] = "streamable-http",
            ["url"] = new Uri(new Uri(origin), McpPath).ToString(),
        }),
    };

    public static JsonObject AiCatalog() => new()
    {
        ["specVersion"] = "1.0",
        ["entries"] = new JsonArray(new JsonObject
        {
            ["identifier"] = "urn:air:autoparts:mcp:catalog",
            ["type"] = ServerCardType,
            ["url"] = ServerCardPath,
        }),
    };

    // GET and HEAD get the document, and any other method 405, as the example's serveDiscovery answers.
    private static async Task Answer(HttpContext context, string contentType, JsonObject document)
    {
        var method = context.Request.Method;
        if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method))
        {
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            context.Response.Headers.Allow = "GET, HEAD";
            return;
        }

        context.Response.ContentType = $"{contentType}; charset=utf-8";
        if (HttpMethods.IsGet(method))
        {
            await context.Response.WriteAsync(document.ToJsonString(Indented) + "\n");
        }
    }
}
