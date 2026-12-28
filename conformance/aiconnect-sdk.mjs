// Reads the server's tools through AI Connect's own McpToolSource from npm, the code an <aiconnect-chat> on a page
// runs: it probes for the 2026-07-28 revision and falls back to the 2025 handshake this server speaks.
//
//   node aiconnect-sdk.mjs http://localhost:5080/api/mcp

import assert from 'node:assert/strict';
import { McpToolSource } from '@tensorpass/aiconnect';

const source = new McpToolSource(process.argv[2] ?? 'http://localhost:5080/api/mcp', 'conformance', { announce: false });

const tools = await source.listTools();
assert.deepEqual(tools.map((tool) => tool.name), ['search_parts', 'get_part']);
assert.equal(tools[0].annotations?.readOnlyHint, true);
console.log(`McpToolSource tools: ${tools.map((tool) => tool.name).join(', ')}`);

const found = JSON.parse(await source.callTool('search_parts', { vehicle: 'Corolla 2016', category: 'brakes' }));
assert.equal(found[0].sku, 'BRK-1042');
console.log('McpToolSource search_parts: BRK-1042');

const wrong = await source.callTool('search_parts', { maxPrice: 'cheap' });
assert.match(String(wrong), /maxPrice must be a price/);
console.log(`McpToolSource tool error reaches the model: ${wrong}`);

console.log('aiconnect sdk: ok');
process.exit(0);
