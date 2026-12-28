// The MCP server's JSON-RPC methods: initialize, ping, tools/list and tools/call. It keeps no session, so every
// request stands on its own and the server scales like any stateless endpoint, as AI Connect's examples do.
// It speaks the 2025 revisions of the protocol, which AI Connect's client falls back to for a server that does not
// answer in the 2026-07-28 revision.

using System.Text.Json;
using System.Text.Json.Nodes;
using AutoParts.Web.Catalog;

namespace AutoParts.Web.Mcp;

public sealed class McpServer(PartsTools tools)
{
    // The newest revision first: a client that asks for a revision outside this list is answered with the newest,
    // and decides whether it can talk to the server, as the specification's version negotiation says.
    public static readonly IReadOnlyList<string> ProtocolVersions = ["2025-11-25", "2025-06-18", "2025-03-26"];

    public const int ParseError = -32700;
    public const int InvalidRequest = -32600;
    public const int MethodNotFound = -32601;
    public const int InvalidParams = -32602;
    public const int InternalError = -32603;

    // The response to one JSON-RPC message, or null for a notification or a client's response, which get none.
    public JsonObject? Handle(JsonElement message)
    {
        if (message.ValueKind != JsonValueKind.Object)
        {
            return Error(null, InvalidRequest, "A JSON-RPC message is an object.");
        }

        var hasId = message.TryGetProperty("id", out var idElement);
        var id = hasId && idElement.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? JsonNode.Parse(idElement.GetRawText())
            : null;

        if (!message.TryGetProperty("method", out var methodElement) || methodElement.ValueKind != JsonValueKind.String)
        {
            // A client's response to a request: this server sends none, so there is nothing to answer.
            var isResponse = hasId && (message.TryGetProperty("result", out _) || message.TryGetProperty("error", out _));
            return isResponse ? null : Error(id, InvalidRequest, "The message has no method.");
        }

        if (!hasId)
        {
            // notifications/initialized and notifications/cancelled need no answer from a stateless server.
            return null;
        }

        var parameters = Property(message, "params");
        try
        {
            return methodElement.GetString() switch
            {
                "initialize" => Result(id, Initialize(parameters)),
                "ping" => Result(id, new JsonObject()),
                "tools/list" => Result(id, new JsonObject { ["tools"] = tools.Definitions() }),
                "tools/call" => CallTool(id, parameters),
                var method => Error(id, MethodNotFound, $"Method not found: {method}"),
            };
        }
        catch (Exception)
        {
            // The visitor's model reads this text, so it says nothing about the server's internals.
            return Error(id, InternalError, "The server failed to answer this request.");
        }
    }

    private static JsonObject Initialize(JsonElement parameters)
    {
        var asked = Property(parameters, "protocolVersion");
        var version = asked.ValueKind == JsonValueKind.String && ProtocolVersions.Contains(asked.GetString())
            ? asked.GetString()!
            : ProtocolVersions[0];

        return new JsonObject
        {
            ["protocolVersion"] = version,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = Discovery.ServerName,
                ["title"] = Discovery.ServerTitle,
                ["version"] = Discovery.ServerVersion,
            },
            ["instructions"] = "Search the catalog with search_parts before you recommend a part, and check its stock " +
                "with get_part before you say it is available. Prices are in US dollars.",
        };
    }

    private JsonObject CallTool(JsonNode? id, JsonElement parameters)
    {
        var name = Property(parameters, "name");
        if (name.ValueKind != JsonValueKind.String)
        {
            return Error(id, InvalidParams, "tools/call needs the tool's name.");
        }

        var result = tools.Call(name.GetString()!, Property(parameters, "arguments"));
        return Result(id, new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = result.Text }),
            ["isError"] = result.IsError,
        });
    }

    private static JsonObject Result(JsonNode? id, JsonObject result) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };

    public static JsonObject Error(JsonNode? id, int code, string message) =>
        new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
        };

    // The property of an object, or an undefined element when the object or the property is missing, so the callers
    // read optional parameters without a branch for each shape a client may send.
    private static JsonElement Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;
}
