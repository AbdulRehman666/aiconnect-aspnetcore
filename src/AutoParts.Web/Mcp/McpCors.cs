// What a browser on another origin needs before it can call this MCP server, and the 403 the MCP specification asks of
// a server for a request whose Origin it does not allow. It follows cors.mjs of AI Connect's Web Components example
// rule for rule. No request to this server carries credentials: AI Connect's McpToolSource sends none and the server
// sets no cookie, so an allow list of * is answered with *.

namespace AutoParts.Web.Mcp;

public static class McpCors
{
    // A preflight's answer is kept 10 minutes, since every JSON POST of the client is preflighted.
    public const string PreflightMaxAgeSeconds = "600";

    // The client reads the session it is given from this header of the answer.
    public const string ExposeHeaders = "mcp-session-id";

    // ALLOWED_ORIGIN names the sites that may call this server from another origin: one origin, several separated by
    // commas, or * for any site. Empty while the page and the server share one origin.
    public static string AllowedOrigins(IConfiguration configuration) => configuration["ALLOWED_ORIGIN"] ?? string.Empty;

    private static string[] AllowList(string? allowed) =>
        (allowed ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool OriginAllowed(string origin, string? allowed)
    {
        var list = AllowList(allowed);
        return list.Contains("*") || list.Contains(origin);
    }

    // The page this server serves calls /api/mcp from the server's own origin: the origin's host is the one the request
    // names. A proxy in front of the server may name another host, so the browser's Sec-Fetch-Site counts as well.
    private static bool OwnOrigin(HttpRequest request, string origin) =>
        request.Headers["Sec-Fetch-Site"] == "same-origin" ||
        (Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
            string.Equals(uri.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase));

    // The headers of the answer to a site on another origin. The preflight names the headers the client will send, and
    // they are allowed as named: the 2026-07-28 revision adds mcp-method, mcp-name and an Mcp-Param header per argument
    // a tool marks, so a fixed list would block the client's first request.
    public static Dictionary<string, string> Headers(string? origin, string? allowed, string? requestedHeaders)
    {
        var headers = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(origin) || !OriginAllowed(origin, allowed))
        {
            return headers;
        }

        var anyOrigin = AllowList(allowed).Contains("*");
        headers["Access-Control-Allow-Origin"] = anyOrigin ? "*" : origin;
        if (!anyOrigin)
        {
            headers["Vary"] = "Origin";
        }

        headers["Access-Control-Allow-Methods"] = "POST";
        if (!string.IsNullOrEmpty(requestedHeaders))
        {
            headers["Access-Control-Allow-Headers"] = requestedHeaders;
        }

        headers["Access-Control-Max-Age"] = PreflightMaxAgeSeconds;
        headers["Access-Control-Expose-Headers"] = ExposeHeaders;
        return headers;
    }

    // Answers 403 to an origin that is neither the server's own nor allowed, a preflight with 204, and a method this
    // server does not take with 405. It stamps a POST with the CORS headers before the MCP handler writes the body.
    // Returns true when the response is already finished.
    public static bool Prepare(HttpContext context, string? allowed)
    {
        var request = context.Request;
        var response = context.Response;
        var origin = request.Headers.Origin.ToString();
        if (origin.Length > 0 && !OwnOrigin(request, origin) && !OriginAllowed(origin, allowed))
        {
            response.StatusCode = StatusCodes.Status403Forbidden;
            return true;
        }

        var headers = Headers(origin, allowed, request.Headers.AccessControlRequestHeaders.ToString());
        foreach (var (name, value) in headers)
        {
            response.Headers[name] = value;
        }

        if (HttpMethods.IsOptions(request.Method))
        {
            response.StatusCode = StatusCodes.Status204NoContent;
            return true;
        }

        if (!HttpMethods.IsPost(request.Method))
        {
            response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            response.Headers.Allow = "POST, OPTIONS";
            return true;
        }

        return false;
    }
}
