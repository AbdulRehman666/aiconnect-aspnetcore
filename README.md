# AI Connect on ASP.NET Core: an auto parts shop whose chat runs on the visitor's AI

[![CI](../../actions/workflows/ci.yml/badge.svg)](../../actions/workflows/ci.yml)
[![Licence](https://img.shields.io/badge/licence-Apache--2.0-blue)](LICENSE)

An auto parts shop that adds [AI Connect](https://github.com/tensorpass/aiconnect)'s `<aiconnect-chat>` to its page and serves its catalog to the chat as an **MCP server written in ASP.NET Core**. A visitor asks "brake pads for my 2016 Corolla?". Their own ChatGPT, Claude or Gemini account answers through AI Wallet, and the model searches the shop's catalog and checks stock through the shop's tools. The shop pays nothing per answer and holds no provider key.

AI Connect's own examples serve their tools from Node.js: the [Web Components bookshop](https://github.com/tensorpass/aiconnect/tree/main/examples/web-components), [Next.js](https://github.com/tensorpass/aiconnect/tree/main/examples/nextjs) and [Vue](https://github.com/tensorpass/aiconnect/tree/main/examples/vue). Many shops, ERPs and line-of-business sites run on .NET, so this project shows the same integration on ASP.NET Core. It follows the bookshop example's server rule for rule (stateless Streamable HTTP, the CORS answers, the 403 for a foreign origin, the Server Card and AI Catalog) and uses nothing outside the ASP.NET Core framework.

## Try it

You need the [.NET SDK](https://dotnet.microsoft.com/download) 8 or later.

```bash
dotnet run --project src/AutoParts.Web
```

Open http://localhost:5080, connect your AI from the chat with [AI Wallet](https://chromewebstore.google.com/detail/ai-wallet/gkmgamdkmlidbjfmheeghkcjdofdafge) or a sign in, and try a suggestion:

- *Brake pads for a 2016 Corolla*: `search_parts` with `vehicle: "Corolla 2016", category: "brakes"` finds the Bosch ceramic pads.
- *Everything for a Suzuki Alto under $20*: the model passes `maxPrice`, finds an air filter and rear brake shoes, and `get_part` tells it the shoes are out of stock.
- *Is the Civic cabin filter in stock?*: `get_part` reads the stock before the model says yes.

## How it works

```mermaid
sequenceDiagram
    participant Page as index.html with aiconnect-chat
    participant Wallet as AI Wallet
    participant Provider as Visitor's AI provider
    participant Api as ASP.NET Core /api/mcp
    Page->>Api: initialize, tools/list (stateless POST)
    Api-->>Page: search_parts, get_part (read-only)
    Page->>Wallet: chat(messages, tools)
    Wallet->>Provider: request with the visitor's own account
    Provider-->>Wallet: tool call search_parts
    Wallet-->>Page: tool call
    Page->>Api: tools/call search_parts
    Api-->>Page: parts that fit the vehicle
    Page->>Wallet: chat with the tool result
    Wallet-->>Page: answer streamed to the visitor
```

| File | What it does |
| --- | --- |
| `src/AutoParts.Web/wwwroot/index.html` | The page: one script tag from jsDelivr, the chat with its system prompt, suggestions and tool labels, and `<link rel="mcp">` |
| `src/AutoParts.Web/Mcp/McpEndpoint.cs` | Streamable HTTP at `/api/mcp`: one JSON-RPC message or a batch per POST, `202` for a notification, `400` with a parse error for bad JSON, `405` for GET |
| `src/AutoParts.Web/Mcp/McpServer.cs` | `initialize` with version negotiation, `ping`, `tools/list`, `tools/call`, JSON-RPC errors |
| `src/AutoParts.Web/Mcp/McpCors.cs` | The answers to a browser on another origin, ported from the example's `cors.mjs` |
| `src/AutoParts.Web/Mcp/Discovery.cs` | The MCP Server Card at `/mcp/server-card` and the AI Catalog at `/.well-known/ai-catalog.json` |
| `src/AutoParts.Web/Catalog/` | Ten parts, the search, and the two tools with their schemas |

Some choices in the code:

- **Vehicles the way a visitor says them.** Each part's fitment reads `Toyota Corolla 2014-2019`. A search for `corolla 2016` matches it because 2016 falls inside the year range, and `corolla 2021` does not. The model passes the visitor's words straight through.
- **A model's mistake is a tool error, not a broken chat.** A `maxPrice` of `"cheap"`, a category outside the enum, an unknown SKU or an unknown tool comes back as `isError: true` with a sentence the model reads and acts on. A price written as text, such as `"50"`, counts as the number, since models do write it that way.
- **The schema tells the model what exists.** `category` is an enum built from the catalog, so the model cannot ask for `brake` when the catalog says `brakes`. `maxPrice` stops at the dearest part. Both tools carry `readOnlyHint`, so an MCP client may run them without asking the visitor.
- **No session.** The server keeps no state between requests, so it scales like any stateless API behind a load balancer.

## Verified against AI Connect's own client

Besides the unit and integration tests, CI starts the server and talks to it with two real clients:

1. `conformance/check.mjs` uses the official MCP TypeScript client over Streamable HTTP. It connects, lists the tools, searches, reads a part and checks that a wrong argument comes back as a tool error.
2. `conformance/aiconnect-sdk.mjs` uses **`McpToolSource` from `@tensorpass/aiconnect`**, the code an `<aiconnect-chat>` runs on a page. It probes for the 2026-07-28 revision, falls back to the 2025 handshake this server speaks, keeps the read-only annotation and passes the tool error to the model.

```bash
dotnet test
dotnet run --project src/AutoParts.Web &
cd conformance && npm ci && npm run check
```

## Use your site key

A TensorPass site key turns on free answers for visitors with no AI account, Sign in with TensorPass, Explore and the connector. Create one with `npx @tensorpass/aiconnect site-key yourshop.example` and add it to the script tag:

```html
<script src="https://cdn.jsdelivr.net/npm/@tensorpass/aiconnect-elements@0.1/dist/aiconnect-elements.js"
  data-site-key="tpk_..." defer></script>
```

## Serve the tools to a chat on another site

A shop whose storefront runs elsewhere, such as Shopify or Wix, can still use this server for its tools. Point the chat at it with `mcp="https://tools.example.com/api/mcp"`, and name the storefront so the browser may call the server:

```bash
ALLOWED_ORIGIN=https://myshop.example dotnet run --project src/AutoParts.Web
```

`ALLOWED_ORIGIN` takes several origins separated by commas, or `*`. A preflight from an allowed origin gets `204` with the origin, the method `POST`, the headers the preflight names (the 2026-07-28 revision adds `mcp-method`, `mcp-name` and `Mcp-Param` headers), `Access-Control-Max-Age: 600` and `mcp-session-id` exposed. Any other origin gets `403`, as the MCP specification asks.

## Deploy

```bash
docker build -t autoparts .
docker run -p 8080:8080 autoparts
```

Behind a reverse proxy that ends TLS, set `X-Forwarded-Proto`, so the Server Card gives the `https` address of `/api/mcp`.

## Licence

Apache License 2.0, like AI Connect.

Built by Rana Abdul Rehman with help from Claude Opus 5.5 (code, tests and this README), reviewed and run by the author.
