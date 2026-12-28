// The documents an app reads to find the MCP server, and the page that carries the chat.

using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AutoParts.Web.Tests;

public class DiscoveryTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task The_server_card_gives_the_full_address_of_the_mcp_server()
    {
        var response = await factory.CreateClient().GetAsync("/mcp/server-card");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/mcp-server-card+json", response.Content.Headers.ContentType?.MediaType);
        var card = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        var remote = card.GetProperty("remotes")[0];
        Assert.Equal("streamable-http", remote.GetProperty("type").GetString());
        Assert.Equal("http://localhost/api/mcp", remote.GetProperty("url").GetString());
    }

    [Fact]
    public async Task A_proxy_that_ends_tls_makes_the_address_https()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/mcp/server-card");
        request.Headers.Add("X-Forwarded-Proto", "https");

        var response = await factory.CreateClient().SendAsync(request);

        var card = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("https://localhost/api/mcp", card.GetProperty("remotes")[0].GetProperty("url").GetString());
    }

    [Fact]
    public async Task The_ai_catalog_lists_the_server_card()
    {
        var response = await factory.CreateClient().GetAsync("/.well-known/ai-catalog.json");

        Assert.Equal("application/ai-catalog+json", response.Content.Headers.ContentType?.MediaType);
        var catalog = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("/mcp/server-card", catalog.GetProperty("entries")[0].GetProperty("url").GetString());
    }

    [Fact]
    public async Task A_post_to_a_discovery_document_is_405()
    {
        var response = await factory.CreateClient().PostAsync("/mcp/server-card", content: null);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task The_page_carries_the_chat_pointed_at_the_mcp_server()
    {
        var page = await factory.CreateClient().GetStringAsync("/");

        Assert.Contains("<aiconnect-chat", page);
        Assert.Contains("mcp=\"/api/mcp\"", page);
        Assert.Contains("<link rel=\"mcp\" href=\"/mcp/server-card\"", page);
    }
}
