// Serves the parts shop page (wwwroot/index.html), its MCP server at /api/mcp and the discovery documents that let an
// app find that server with no configuration. The chat on the page is AI Connect's <aiconnect-chat>: the visitor's own
// AI account answers, and the model reads this shop's catalog through the MCP tools served here.

using AutoParts.Web.Catalog;
using AutoParts.Web.Mcp;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<PartsCatalog>();
builder.Services.AddSingleton<PartsTools>();
builder.Services.AddSingleton<McpServer>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapMcp(Discovery.McpPath);
app.MapDiscovery();

app.Run();

// Lets the integration tests start the app with WebApplicationFactory<Program>.
public partial class Program
{
}
