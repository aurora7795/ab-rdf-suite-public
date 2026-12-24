# AbRdfSuite.Mcp

A [Model Context Protocol](https://modelcontextprotocol.io) server over Ariadne. An MCP client (Claude Desktop, Claude Code, an IDE agent) gets the store's schema and can run EQL and bounded SPARQL against any SPARQL 1.1 store. It speaks JSON-RPC over standard input and output (the stdio transport) and has no dependencies beyond Ariadne.

**This server is read-only.** Nothing it offers can change the store (see Guardrails). Proposing changes for a human to approve comes with staged change sets (#45).

## Run it

```bash
dotnet run --project src/AbRdfSuite.Mcp -- --endpoint http://localhost:3030/ds/sparql --namespace http://example.org/demo#
dotnet run --project src/AbRdfSuite.Mcp -- --file samples/demo.nq --namespace http://example.org/demo#
```

| Option | Meaning |
| --- | --- |
| `--endpoint <url>` | SPARQL query endpoint (Fuseki, Oxigraph, GraphDB, Virtuoso, ...). |
| `--file <path.nq>` | An N-Quads file, loaded into memory and never written. |
| `--namespace <iri>` | Ariadne namespace for type names that are not IRIs, such as `Person`. |
| `--max-rows <n>` | The most rows one call returns (default 200). |
| `--timeout <seconds>` | The most time one call may take (default 30). |

To use it from a client, register it as a stdio server. For Claude Desktop or Claude Code, for example:

```json
{
  "mcpServers": {
    "abrdf": {
      "command": "dotnet",
      "args": ["run", "--project", "src/AbRdfSuite.Mcp", "--", "--file", "samples/demo.nq", "--namespace", "http://example.org/demo#"]
    }
  }
}
```

The server never prints anything but protocol messages on standard output.

## Tools

| Tool | What it does |
| --- | --- |
| `describe_schema` | Lists entity types (with attributes) and link types (with the types they connect). With `kind` (`entity` or `link`) and `name` it describes one type. Call it first. |
| `run_eql` | Runs read-only EQL: `SELECT`, `LIST ALL_ENTITY_TYPES`, `LIST ALL_LINK_TYPES`, `DESCRIBE`. `dry_run: true` only checks the syntax. Results are tables or networks as JSON. |
| `run_sparql` | Runs a bounded SPARQL 1.1 `SELECT` or `ASK`. |

## Resources and prompt

Models write better EQL when they see the schema and worked examples first, so the server offers both as MCP resources, plus a prompt that puts them together.

| Resource | What it holds |
| --- | --- |
| `abrdf://schema` | A compact summary, one line per type: `Person(age integer, name string, role string)` and `worksFor: Person to Company (directional)`. Built from the store, so it always matches the data. |
| `abrdf://eql/grammar` | The EQL grammar page ([docs/eql-grammar.md](../../docs/eql-grammar.md)), the same text the parser is checked against. |
| `abrdf://eql/examples` | 26 questions with the EQL that answers them, written for the demo dataset (`samples/demo.nq`): filters, `BETWEEN`, `IN`, `LIKE`, `DESCRIBE`, `LIST` and network searches over one, two and elastic links. A test runs every one against the demo data, so they cannot go stale. |

The prompt `write_eql` (argument `question`) teaches EQL in one message: rules, the live schema, the grammar, the examples and the question. Use it from a client's prompt menu, or as the system prompt of an assistant. It is also the prompt side of the in-client assistant (#19).

## Guardrails

- **Read-only.** EQL that creates, updates, deletes, alters or opens a transaction is refused, as are SPARQL updates, `CONSTRUCT`, `DESCRIBE` and `SERVICE` (federation). A refused call changes nothing, even when the write is the second statement.
- **Bounded.** At most `--max-rows` rows come back (a SPARQL query without a `LIMIT`, or with a larger one, is capped), the result says `"truncated": true` when rows were cut, a call is abandoned after `--timeout` seconds, a result over 60,000 characters is refused, and one call holds at most five EQL statements.
- **Checked before it runs.** EQL and SPARQL are parsed first. A syntax error comes back as `{"error": {"code": "syntax", "message": ..., "line": ..., "column": ..., "hint": ...}}` so a model can fix it. Other codes: `read_only`, `federation`, `empty`, `too_many_statements`, `missing_argument`, `unknown_tool`, `timeout`, `too_large`, `store_error`.
- **Results are data.** Every result carries `"untrusted_data": true` and a notice, and the server's instructions tell the model not to follow text found in entity names or values (prompt-injection hygiene).
- **No HTTP transport yet.** When it arrives (#191), writes over it will need an explicit setting.

## Tests

`dotnet test tests/AbRdfSuite.Mcp.Tests`. The live test, which runs the tools against Fuseki and Oxigraph, starts Docker containers or uses `ABRDF_LIVE_FUSEKI` and `ABRDF_LIVE_OXIGRAPH` (see [docs/backend.md](../../docs/backend.md)); without either it is skipped.
