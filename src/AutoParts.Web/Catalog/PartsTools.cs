// The shop's two MCP tools, search_parts and get_part: their definitions as tools/list gives them, and the calls as
// tools/call runs them. A model's mistake in an argument comes back as a tool error the model reads and corrects,
// rather than a protocol error the visitor would see as a broken chat.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AutoParts.Web.Catalog;

public sealed record ToolResult(string Text, bool IsError);

public sealed class PartsTools(PartsCatalog catalog)
{
    public const string SearchParts = "search_parts";
    public const string GetPart = "get_part";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // A fresh tree on each call, since a JsonNode can sit in only one response.
    public JsonArray Definitions() => new()
    {
        new JsonObject
        {
            ["name"] = SearchParts,
            ["title"] = "Search parts",
            // A model asked for "everything for my Corolla" would otherwise search category by category.
            ["description"] = "Find car parts in the shop's catalog by words of the name, category, the visitor's " +
                "vehicle and a maximum price. Every argument is optional, and with none it lists the whole catalog. " +
                "Each part comes with its SKU, price in US dollars, the vehicles it fits and how many are in stock.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["query"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["description"] = "Words of the part's name or brand, such as \"spark plug\" or \"bosch\".",
                    },
                    ["category"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JsonArray(PartsCatalog.Categories.Select(c => (JsonNode?)c).ToArray()),
                        ["description"] = "The kind of part. Leave it out for any kind.",
                    },
                    ["vehicle"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["description"] = "The visitor's car as make, model and year, such as \"Toyota Corolla 2016\" " +
                            "or \"Civic 2018\". Leave it out to search every vehicle.",
                    },
                    ["maxPrice"] = new JsonObject
                    {
                        ["type"] = "number",
                        ["maximum"] = PartsCatalog.HighestPrice,
                        ["description"] = "The highest price in US dollars. Leave it out for any price.",
                    },
                },
            },
            // readOnlyHint tells an MCP client the search only reads the catalog, so it may run it without asking.
            ["annotations"] = new JsonObject { ["readOnlyHint"] = true },
        },
        new JsonObject
        {
            ["name"] = GetPart,
            ["title"] = "Get a part",
            ["description"] = "Read one part by its SKU, such as BRK-1042, with its stock. Use it before you tell the " +
                "visitor a part is available, since stock changes during the day.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["sku"] = new JsonObject { ["type"] = "string", ["description"] = "The part's SKU from search_parts." },
                },
                ["required"] = new JsonArray("sku"),
            },
            ["annotations"] = new JsonObject { ["readOnlyHint"] = true },
        },
    };

    public bool Knows(string name) => name is SearchParts or GetPart;

    public ToolResult Call(string name, JsonElement arguments) => name switch
    {
        SearchParts => Search(arguments),
        GetPart => Get(arguments),
        _ => new ToolResult($"Unknown tool {name}. The tools are {SearchParts} and {GetPart}.", IsError: true),
    };

    private ToolResult Search(JsonElement arguments)
    {
        var price = ReadMaxPrice(Argument(arguments, "maxPrice"));
        if (price.Error is not null)
        {
            return new ToolResult(price.Error, IsError: true);
        }

        var category = ReadString(Argument(arguments, "category"));
        if (category is not null &&
            !PartsCatalog.Categories.Contains(category, StringComparer.OrdinalIgnoreCase))
        {
            return new ToolResult(
                $"category must be one of {string.Join(", ", PartsCatalog.Categories)}, or left out. It was \"{category}\".",
                IsError: true);
        }

        var parts = catalog.Search(
            ReadString(Argument(arguments, "query")),
            category,
            ReadString(Argument(arguments, "vehicle")),
            price.Value);
        return new ToolResult(JsonSerializer.Serialize(parts, Json), IsError: false);
    }

    private ToolResult Get(JsonElement arguments)
    {
        var sku = ReadString(Argument(arguments, "sku"));
        if (sku is null)
        {
            return new ToolResult("sku is required, such as BRK-1042. Find it with search_parts.", IsError: true);
        }

        var part = catalog.Find(sku);
        return part is null
            ? new ToolResult($"No part has the SKU {sku}. Find the SKU with search_parts.", IsError: true)
            : new ToolResult(JsonSerializer.Serialize(part, Json), IsError: false);
    }

    // The price limit the model sent. A model may write it as text, such as "50", so a numeric string counts as the
    // number it names, and null or no value means any price. Any other value is an error the model reads and corrects,
    // since a search without the limit would offer parts dearer than the visitor asked for.
    public static (decimal? Value, string? Error) ReadMaxPrice(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Undefined:
            case JsonValueKind.Null:
                return (null, null);
            case JsonValueKind.Number when value.TryGetDecimal(out var number):
                return (number, null);
            case JsonValueKind.String when decimal.TryParse(
                value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed):
                return (parsed, null);
            default:
                return (null, $"maxPrice must be a price in US dollars, such as 50, or left out. It was {value.GetRawText()}.");
        }
    }

    private static string? ReadString(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : null;

    // The argument of that name, or an undefined element when the model sent no arguments object or left it out.
    private static JsonElement Argument(JsonElement arguments, string name) =>
        arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty(name, out var value) ? value : default;
}
