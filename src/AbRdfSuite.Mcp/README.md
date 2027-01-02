# AbRdfSuite.Mcp

<!-- mcp-name: io.github.aurora7795/ab-rdf-suite -->

A [Model Context Protocol](https://modelcontextprotocol.io) server over Ariadne. An MCP client (Claude Desktop, Claude Code, an IDE agent) gets the store's schema and can run EQL and bounded SPARQL against any SPARQL 1.1 store. It speaks JSON-RPC over standard input and output (the stdio transport) and has no dependencies beyond Ariadne.

**By default this server is read-only.** Nothing it offers can change the store (see Guardrails). With `--changes <folder>` an agent can also *propose* changes, which a person approves or rejects (see Proposing changes); the agent can never approve its own.

## Run it

With the .NET 10 SDK or later installed, no clone or build is needed: `dnx` downloads the tool from nuget.org and runs it (the packages are self-contained, trimmed and precompiled, so no .NET 11 runtime is needed either). `--yes` accepts the download without asking, which a client cannot answer.

```bash
dnx AbRdfSuite.Mcp@0.1.0-preview.2 --yes -- --store http://localhost:3030/ds/sparql --namespace http://example.org/demo#
```

To keep it installed, `dotnet tool install --global AbRdfSuite.Mcp --prerelease` gives a command called `abrdf-mcp`. The server is also listed in the [MCP Registry](https://registry.modelcontextprotocol.io/) as `io.github.aurora7795/ab-rdf-suite`. From a clone of this repository:

```bash
dotnet run --project src/AbRdfSuite.Mcp -- --endpoint http://localhost:3030/ds/sparql --namespace http://example.org/demo#
dotnet run --project src/AbRdfSuite.Mcp -- --file samples/demo.nq --namespace http://example.org/demo#
```

| Option | Meaning |
| --- | --- |
| `--store <url or path>` | One setting for either: an `http://` or `https://` value is used as `--endpoint`, anything else as `--file`. |
| `--endpoint <url>` | SPARQL query endpoint (Fuseki, Oxigraph, GraphDB, Virtuoso, ...). |
| `--file <path.nq>` | An N-Quads file, loaded into memory and never written. |
| `--store <url or path>` | One setting for either: an `http://` or `https://` value is used as `--endpoint`, anything else as `--file`. The Claude Desktop bundle uses it. |
| `--namespace <iri>` | Ariadne namespace for type names that are not IRIs, such as `Person`. |
| `--max-rows <n>` | The most rows one call returns (default 200). |
| `--timeout <seconds>` | The most time one call may take (default 30). |
| `--changes <folder>` | Turns on `propose_change` and `list_changes`; proposed change sets are kept as JSON files in this folder. |
| `--http <port>` | Serve over HTTP (see HTTP transport) instead of stdio. |
| `--bind <address>` | Address for `--http` (default `127.0.0.1`; IPv4 or `localhost`). |
| `--token-env <name>` | Environment variable that holds the bearer token (default `ABRDF_MCP_TOKEN`). |
| `--http-allow-changes` | With `--changes` and `--http`: offer `propose_change` over HTTP. |
| `--update-endpoint <url>` | The SPARQL update endpoint, used only when a person approves a change set (defaults to `--endpoint`). |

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

## Install in Claude Desktop (no .NET needed)

Each release has a bundle per platform on the [GitHub Releases page](https://github.com/aurora7795/ab-rdf-suite-public/releases): `AbRdfSuite-mcp-<version>-win-x64.mcpb`, `...-osx-arm64.mcpb` (Apple silicon) and `...-osx-x64.mcpb` (Intel). The server inside is self-contained.

1. Download the bundle for your computer and double-click it (or drag it into Claude Desktop, or use Settings, Extensions, Advanced settings, Install Extension).
2. In the install window, fill in **Store**: a SPARQL endpoint such as `http://localhost:3030/ds/sparql`, or the full path of an N-Quads file. Set **Namespace** if your type names are not full IRIs (the default is the demo namespace).
3. Start a new chat and ask, for example, "What entity types does my store have?".

The bundle is unsigned, so macOS and Windows warn the first time the server starts: on macOS, Privacy and Security, Allow Anyway (or `xattr -dr com.apple.quarantine` on the unzipped server); on Windows, More info, Run anyway. Claude Desktop runs on macOS and Windows only; on Linux run the server as described under Run it above. The checksums are in `SHA256SUMS.txt` on the release.

## Tools

| Tool | What it does |
| --- | --- |
| `describe_schema` | Lists entity types (with attributes) and link types (with the types they connect). With `kind` (`entity` or `link`) and `name` it describes one type. Call it first. |
| `run_eql` | Runs read-only EQL: `SELECT`, `LIST ALL_ENTITY_TYPES`, `LIST ALL_LINK_TYPES`, `DESCRIBE`. `dry_run: true` only checks the syntax. Results are tables or networks as JSON. |
| `run_sparql` | Runs a bounded SPARQL 1.1 `SELECT` or `ASK`. |
| `propose_change` | Only with `--changes`. Stages EQL that creates, updates or deletes entities, links or types as a change set. Returns the id and the SPARQL Update a reviewer will read. Nothing changes. |
| `list_changes` | Only with `--changes`. Lists change sets and their status (`pending`, `approved`, `rejected`, `failed`), or shows one by `id`. |

## Resources and prompt

Models write better EQL when they see the schema and worked examples first, so the server offers both as MCP resources, plus a prompt that puts them together.

| Resource | What it holds |
| --- | --- |
| `abrdf://schema` | A compact summary, one line per type: `Person(age integer, name string, role string)` and `worksFor: Person to Company (directional)`. Built from the store, so it always matches the data. |
| `abrdf://eql/grammar` | The EQL grammar page ([docs/eql-grammar.md](../../docs/eql-grammar.md)), the same text the parser is checked against. |
| `abrdf://eql/examples` | 26 questions with the EQL that answers them, written for the demo dataset (`samples/demo.nq`): filters, `BETWEEN`, `IN`, `LIKE`, `DESCRIBE`, `LIST` and network searches over one, two and elastic links. A test runs every one against the demo data, so they cannot go stale. |

The prompt `write_eql` (argument `question`) teaches EQL in one message: rules, the live schema, the grammar, the examples and the question. Use it from a client's prompt menu, or as the system prompt of an assistant. It is also the prompt side of the in-client assistant (#19).

## HTTP transport

`--http <port>` serves the MCP Streamable HTTP transport at `POST /mcp`: one JSON-RPC message per request, answered with `application/json` (no sessions, no batches, no server-sent streams).

- It listens on `127.0.0.1` by default. With no token, requests that carry an `Origin` header from outside loopback are refused, so a web page cannot reach it.
- Any other `--bind` address needs a bearer token in the environment variable named by `--token-env`; without one the server refuses to start. Clients send `Authorization: Bearer <token>`.
- Writes stay off: `propose_change` and `list_changes` are offered over HTTP only with `--http-allow-changes` (and `--changes`). Approving a change set is never possible over HTTP.
- The server speaks plain HTTP. Put it behind a TLS proxy before exposing it beyond a trusted network.

```bash
ABRDF_MCP_TOKEN=change-me dotnet run --project src/AbRdfSuite.Mcp -- --endpoint http://localhost:3030/ds/sparql --http 8765 --bind 0.0.0.0
```

## Proposing changes

An agent should propose edits, not apply them silently (#45). With `--changes <folder>` the server offers `propose_change`:

1. The agent sends EQL such as `CREATE ENTITY Person (name 'Ada', age 36);` and a title.
2. Ariadne runs the EQL against the store as it would run it, but captures the SPARQL Update instead of sending it. The change set holds the EQL, what each statement does, and the generated update, with any new identifiers already chosen, so what is reviewed is what is applied. **Nothing reaches the store.**
3. A person reviews it outside the conversation and approves or rejects it. There is no approve tool: a model cannot approve its own work.
4. On approval the update is sent as one SPARQL Update request, which Fuseki and Oxigraph apply atomically. On rejection the store is not contacted.

```bash
abrdf-mcp changes list --changes ./changes
abrdf-mcp changes show cs-1a2b3c4d --changes ./changes
abrdf-mcp changes approve cs-1a2b3c4d --changes ./changes --endpoint http://localhost:3030/ds/sparql --update-endpoint http://localhost:3030/ds/update
abrdf-mcp changes reject cs-1a2b3c4d --changes ./changes --note "keep Bob"
```

The agent can see the outcome with `list_changes`. Limits: at most five statements and 500 updates per set; statements cannot read, and cannot depend on a type or entity another statement of the same set creates (propose the type first, and its data after approval); the store may change between proposal and approval, and the update is applied as staged. Approving with `--file` rewrites that file, so use `--endpoint` while a server is running. The Morse client reviews the same folder: set it under Settings, then open **New tab → Changes** to see what a proposal would add, change or remove as a graph and approve or reject it there.

## Guardrails

- **Read-only tools.** EQL that creates, updates, deletes, alters or opens a transaction is refused, as are SPARQL updates, `CONSTRUCT`, `DESCRIBE` and `SERVICE` (federation). A refused call changes nothing, even when the write is the second statement.
- **Bounded.** At most `--max-rows` rows come back (a SPARQL query without a `LIMIT`, or with a larger one, is capped), the result says `"truncated": true` when rows were cut, a call is abandoned after `--timeout` seconds, a result over 60,000 characters is refused, and one call holds at most five EQL statements.
- **Checked before it runs.** EQL and SPARQL are parsed first. A syntax error comes back as `{"error": {"code": "syntax", "message": ..., "line": ..., "column": ..., "hint": ...}}` so a model can fix it. Other codes: `read_only`, `federation`, `empty`, `too_many_statements`, `missing_argument`, `unknown_tool`, `timeout`, `too_large`, `store_error`.
- **Results are data.** Every result carries `"untrusted_data": true` and a notice, and the server's instructions tell the model not to follow text found in entity names or values (prompt-injection hygiene).
- **No HTTP transport yet.** When it arrives (#191), proposing changes over it will need an explicit setting.

## Tests

`dotnet test tests/AbRdfSuite.Mcp.Tests`. The live test, which runs the tools against Fuseki and Oxigraph, starts Docker containers or uses `ABRDF_LIVE_FUSEKI` and `ABRDF_LIVE_OXIGRAPH` (see [docs/backend.md](../../docs/backend.md)); without either it is skipped.
