// Talks to a running server with the official MCP TypeScript client over Streamable HTTP, the transport AI Connect's
// McpToolSource uses, and checks what a chat on the page would do: connect, list the tools, search, read a part, and
// get a tool error back for a wrong argument. CI runs it against the ASP.NET Core server.
//
//   node check.mjs http://localhost:5080/api/mcp

import assert from 'node:assert/strict';
import { Client } from '@modelcontextprotocol/sdk/client/index.js';
import { StreamableHTTPClientTransport } from '@modelcontextprotocol/sdk/client/streamableHttp.js';

const url = new URL(process.argv[2] ?? 'http://localhost:5080/api/mcp');

function text(result) {
  return result.content.find((part) => part.type === 'text')?.text ?? '';
}

async function main() {
  const client = new Client({ name: 'aiconnect-aspnetcore-conformance', version: '0.1.0' });
  await client.connect(new StreamableHTTPClientTransport(url));
  console.log(`connected: ${client.getServerVersion()?.name}, protocol ${client.getNegotiatedProtocolVersion?.() ?? '?'}`);

  const { tools } = await client.listTools();
  const names = tools.map((tool) => tool.name);
  console.log(`tools: ${names.join(', ')}`);

  if (names.includes('search_parts')) {
    const search = await client.callTool({
      name: 'search_parts',
      arguments: { vehicle: 'Corolla 2016', category: 'brakes' },
    });
    assert.equal(search.isError, false);
    assert.equal(JSON.parse(text(search))[0].sku, 'BRK-1042');
    console.log('search_parts: Corolla 2016 brakes -> BRK-1042');

    const part = await client.callTool({ name: 'get_part', arguments: { sku: 'BRK-3307' } });
    assert.equal(JSON.parse(text(part)).inStock, 0);
    console.log('get_part: BRK-3307 is out of stock');

    const wrong = await client.callTool({ name: 'search_parts', arguments: { maxPrice: 'cheap' } });
    assert.equal(wrong.isError, true);
    console.log(`wrong argument -> tool error: ${text(wrong)}`);
  } else {
    // Any other MCP server, such as the bookshop of AI Connect's own example, only gets its first tool called.
    const first = await client.callTool({ name: names[0], arguments: {} });
    console.log(`${names[0]}: ${text(first).slice(0, 80)}...`);
  }

  await client.close();
  console.log('conformance: ok');
}

main().catch((error) => {
  console.error(error);
  process.exit(1);
});
