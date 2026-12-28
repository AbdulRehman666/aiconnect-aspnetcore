// The MCP endpoint as AI Connect's client meets it: the handshake, the tool list, tool calls and their errors, the
// JSON-RPC errors, notifications, and the answers to browsers on other origins.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace AutoParts.Web.Tests;

public class McpEndpointTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private static async Task<HttpResponseMessage> Post(HttpClient client, string json, string? origin = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/mcp")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> Rpc(HttpClient client, string method, string parameters = "{}")
    {
        var response = await Post(client, $$"""{"jsonrpc":"2.0","id":7,"method":"{{method}}","params":{{parameters}}}""");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(7, body.GetProperty("id").GetInt32());
        return body;
    }

    private static string ToolText(JsonElement body) =>
        body.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;

    private static bool IsError(JsonElement body) => body.GetProperty("result").GetProperty("isError").GetBoolean();

    [Fact]
    public async Task Initialize_answers_in_the_revision_the_client_asks_for()
    {
        var body = await Rpc(factory.CreateClient(), "initialize",
            """{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}""");

        var result = body.GetProperty("result");
        Assert.Equal("2025-06-18", result.GetProperty("protocolVersion").GetString());
        Assert.Equal("autoparts", result.GetProperty("serverInfo").GetProperty("name").GetString());
        Assert.True(result.GetProperty("capabilities").TryGetProperty("tools", out _));
    }

    [Fact]
    public async Task Initialize_answers_an_unknown_revision_with_the_newest_it_serves()
    {
        var body = await Rpc(factory.CreateClient(), "initialize", """{"protocolVersion":"1999-01-01"}""");

        Assert.Equal("2025-11-25", body.GetProperty("result").GetProperty("protocolVersion").GetString());
    }

    [Fact]
    public async Task The_tool_list_gives_both_tools_as_read_only()
    {
        var body = await Rpc(factory.CreateClient(), "tools/list");

        var tools = body.GetProperty("result").GetProperty("tools").EnumerateArray().ToList();
        Assert.Equal(new[] { "search_parts", "get_part" }, tools.Select(tool => tool.GetProperty("name").GetString()));
        Assert.All(tools, tool =>
            Assert.True(tool.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean()));
        var categories = tools[0].GetProperty("inputSchema").GetProperty("properties").GetProperty("category");
        Assert.Contains("brakes", categories.GetProperty("enum").EnumerateArray().Select(item => item.GetString()));
    }

    [Fact]
    public async Task A_search_returns_the_parts_that_fit_the_vehicle()
    {
        var body = await Rpc(factory.CreateClient(), "tools/call",
            """{"name":"search_parts","arguments":{"vehicle":"Corolla 2016","category":"brakes"}}""");

        Assert.False(IsError(body));
        var parts = JsonDocument.Parse(ToolText(body)).RootElement;
        Assert.Equal("BRK-1042", parts[0].GetProperty("sku").GetString());
        Assert.Equal(1, parts.GetArrayLength());
    }

    [Fact]
    public async Task A_price_limit_written_as_text_still_filters()
    {
        var body = await Rpc(factory.CreateClient(), "tools/call",
            """{"name":"search_parts","arguments":{"maxPrice":"10"}}""");

        var prices = JsonDocument.Parse(ToolText(body)).RootElement.EnumerateArray()
            .Select(part => part.GetProperty("priceUsd").GetDecimal()).ToList();
        Assert.NotEmpty(prices);
        Assert.All(prices, price => Assert.True(price <= 10));
    }

    [Theory]
    [InlineData("""{"name":"search_parts","arguments":{"maxPrice":"cheap"}}""", "maxPrice must be a price")]
    [InlineData("""{"name":"search_parts","arguments":{"category":"tyres"}}""", "category must be one of")]
    [InlineData("""{"name":"get_part","arguments":{"sku":"NOPE-1"}}""", "No part has the SKU")]
    [InlineData("""{"name":"get_part","arguments":{}}""", "sku is required")]
    [InlineData("""{"name":"order_parts","arguments":{}}""", "Unknown tool")]
    public async Task A_wrong_argument_is_a_tool_error_the_model_can_correct(string parameters, string message)
    {
        var body = await Rpc(factory.CreateClient(), "tools/call", parameters);

        Assert.True(IsError(body));
        Assert.Contains(message, ToolText(body));
    }

    [Fact]
    public async Task Get_part_reads_the_stock()
    {
        var body = await Rpc(factory.CreateClient(), "tools/call", """{"name":"get_part","arguments":{"sku":"brk-3307"}}""");

        var part = JsonDocument.Parse(ToolText(body)).RootElement;
        Assert.Equal("BRK-3307", part.GetProperty("sku").GetString());
        Assert.Equal(0, part.GetProperty("inStock").GetInt32());
    }

    [Fact]
    public async Task An_unknown_method_is_a_method_not_found_error()
    {
        var body = await Rpc(factory.CreateClient(), "resources/list");

        Assert.Equal(-32601, body.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task A_notification_gets_202_with_no_body()
    {
        var response = await Post(factory.CreateClient(), """{"jsonrpc":"2.0","method":"notifications/initialized"}""");

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_batch_gets_one_answer_per_request()
    {
        var response = await Post(factory.CreateClient(),
            """[{"jsonrpc":"2.0","id":1,"method":"ping"},{"jsonrpc":"2.0","method":"notifications/initialized"},{"jsonrpc":"2.0","id":2,"method":"tools/list"}]""");

        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(new[] { 1, 2 }, body.EnumerateArray().Select(item => item.GetProperty("id").GetInt32()));
    }

    [Fact]
    public async Task Malformed_json_is_a_parse_error()
    {
        var response = await Post(factory.CreateClient(), "{not json");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(-32700, body.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task Get_is_405_since_the_server_opens_no_event_stream()
    {
        var response = await factory.CreateClient().GetAsync("/api/mcp");

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task A_page_on_another_origin_is_refused_unless_allowed()
    {
        var response = await Post(factory.CreateClient(), """{"jsonrpc":"2.0","id":1,"method":"ping"}""",
            origin: "https://elsewhere.example");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task An_allowed_site_gets_its_preflight_and_its_answer()
    {
        var client = factory
            .WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ALLOWED_ORIGIN"] = "https://shop.example, https://other.example",
                })))
            .CreateClient();

        var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/mcp");
        preflight.Headers.Add("Origin", "https://shop.example");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "content-type, mcp-protocol-version, mcp-method");
        var answer = await client.SendAsync(preflight);

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        Assert.Equal("https://shop.example", answer.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("content-type, mcp-protocol-version, mcp-method",
            answer.Headers.GetValues("Access-Control-Allow-Headers").Single());
        Assert.Equal("600", answer.Headers.GetValues("Access-Control-Max-Age").Single());

        var post = await Post(client, """{"jsonrpc":"2.0","id":1,"method":"ping"}""", origin: "https://shop.example");
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        Assert.Equal("mcp-session-id", post.Headers.GetValues("Access-Control-Expose-Headers").Single());
    }
}
