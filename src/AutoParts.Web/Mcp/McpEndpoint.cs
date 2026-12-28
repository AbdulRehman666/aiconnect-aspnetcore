// The Streamable HTTP endpoint of the MCP server: one POST carries one JSON-RPC message, or a batch from a client of the
// 2025-03-26 revision, and gets its answer as application/json. A notification gets 202 with no body. The server
// opens no event stream, so GET gets 405, which the specification allows a server that sends no messages of its own.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace AutoParts.Web.Mcp;

public static class McpEndpoint
{
    // A request body larger than this is no tool call a model writes for this catalog.
    private const long MaxBodyBytes = 1024 * 1024;

    private static readonly string[] AllMethods = ["GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS"];

    public static IEndpointRouteBuilder MapMcp(this IEndpointRouteBuilder app, string path)
    {
        app.MapMethods(path, AllMethods, (HttpContext context, McpServer server, IConfiguration configuration) =>
            HandleAsync(context, server, configuration));
        return app;
    }

    private static async Task HandleAsync(HttpContext context, McpServer server, IConfiguration configuration)
    {
        if (McpCors.Prepare(context, McpCors.AllowedOrigins(configuration)))
        {
            return;
        }

        if (context.Request.ContentLength > MaxBodyBytes)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return;
        }

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
        }
        catch (JsonException)
        {
            await Write(context, StatusCodes.Status400BadRequest,
                McpServer.Error(null, McpServer.ParseError, "The body is not valid JSON."));
            return;
        }

        using (document)
        {
            var root = document.RootElement;
            JsonNode? answer;
            if (root.ValueKind == JsonValueKind.Array)
            {
                var answers = root.EnumerateArray().Select(server.Handle).Where(item => item is not null).ToArray();
                answer = answers.Length == 0 ? null : new JsonArray(answers.Cast<JsonNode?>().ToArray());
            }
            else
            {
                answer = server.Handle(root);
            }

            if (answer is null)
            {
                context.Response.StatusCode = StatusCodes.Status202Accepted;
                return;
            }

            await Write(context, StatusCodes.Status200OK, answer);
        }
    }

    private static Task Write(HttpContext context, int status, JsonNode body)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json; charset=utf-8";
        return context.Response.WriteAsync(body.ToJsonString());
    }
}
