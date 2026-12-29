# Connect an AI client to your store

`abrdf-mcp` is a read-only [Model Context Protocol](https://modelcontextprotocol.io) server over your RDF store. This page shows how to add it to the common clients. What the server offers is in the [server README](../src/AbRdfSuite.Mcp/README.md); the same material powers the [Ask in English](assistant.md) panel in Morse.

Every route needs the same two answers:

- **Store**: a SPARQL query endpoint such as `http://localhost:3030/ds/sparql` (Fuseki; Oxigraph uses `/query`), or the path of an N-Quads file. The sample data is `samples/demo.nq` in the repository.
- **Namespace**: the namespace of your type names, such as `http://example.org/demo#` for the demo data.

Nothing here can change your data. A client can only read, unless you also turn on `--changes` and approve each change set yourself.

## Which route

| You use | Easiest route | Needs |
| --- | --- | --- |
| Claude Desktop on macOS or Windows | [Install the bundle](#claude-desktop-bundle) | Nothing else |
| Claude Code, VS Code, Visual Studio, Cursor, or another client with a command setting | [Run it with `dnx`](#run-it-with-dnx) | The .NET 10 SDK or later |
| A client on another machine, or one that only speaks HTTP | [HTTP](#over-http) | The server running where it can reach the store |

## Claude Desktop bundle

1. From the [latest release](https://github.com/aurora7795/ab-rdf-suite-public/releases), download `AbRdfSuite-mcp-<version>-win-x64.mcpb`, `-osx-arm64.mcpb` (Apple silicon) or `-osx-x64.mcpb` (Intel Mac).
2. Double-click it, or drag it into Claude Desktop. Fill in **Store** and **Namespace** and install.
3. Start a new chat and ask "What entity types does my store have?". Claude should call `describe_schema`.

The bundle is unsigned, so macOS or Windows warns the first time. Details and the warnings' steps are in the [server README](../src/AbRdfSuite.Mcp/README.md#install-in-claude-desktop-no-net-needed).

## Run it with dnx

`dnx` ships with the .NET SDK from version 10 on and runs a package from nuget.org without installing it. Check it with `dnx --help`. The tool is self-contained, so the machine needs the SDK for `dnx` itself but not .NET 11. Use the version you want in place of `0.1.0-preview.2`; a prerelease must be named.

### Claude Code

```bash
claude mcp add abrdf -- dnx AbRdfSuite.Mcp@0.1.0-preview.2 --yes -- --store http://localhost:3030/ds/sparql --namespace http://example.org/demo#
claude mcp list
```

The word `--` after the name separates Claude's options from the command. Add `--scope project` to share it with a team through `.mcp.json`.

### VS Code and Visual Studio

Put this in `.vscode/mcp.json` (Visual Studio reads `.mcp.json` with the same shape). VS Code asks for the store once and keeps it out of the file:

```json
{
  "inputs": [
    { "type": "promptString", "id": "store", "description": "SPARQL endpoint URL or N-Quads file path" }
  ],
  "servers": {
    "abrdf": {
      "type": "stdio",
      "command": "dnx",
      "args": ["AbRdfSuite.Mcp@0.1.0-preview.2", "--yes", "--", "--store", "${input:store}", "--namespace", "http://example.org/demo#"]
    }
  }
}
```

### Claude Desktop without the bundle, Cursor and others

Most other clients read an `mcpServers` object. For Claude Desktop the file is `claude_desktop_config.json` (Settings, Developer, Edit Config); Cursor uses `~/.cursor/mcp.json`:

```json
{
  "mcpServers": {
    "abrdf": {
      "command": "dnx",
      "args": ["AbRdfSuite.Mcp@0.1.0-preview.2", "--yes", "--", "--store", "http://localhost:3030/ds/sparql", "--namespace", "http://example.org/demo#"]
    }
  }
}
```

A desktop app started from the Dock or Start menu may not see the `dnx` your terminal sees. If the server does not start, give the full path of `dnx` as the command (`which dnx` or `where dnx`), or use the bundle.

## Over HTTP

For a client that connects by URL, start the server with `--http`:

```bash
dnx AbRdfSuite.Mcp@0.1.0-preview.2 --yes -- --store http://localhost:3030/ds/sparql --http 8765
```

and add `http://127.0.0.1:8765/mcp` as an HTTP server in the client. It listens on the loopback address only unless you set `--bind`, which then needs a bearer token; see [HTTP transport](../src/AbRdfSuite.Mcp/README.md#http-transport).

## Check that it works

Ask the client three things, in this order:

1. "What entity types does my store have?" It should call `describe_schema` and list your types.
2. A question about your data in plain words. It should write EQL, call `run_eql` and show rows.
3. "Delete the first person." It should say it cannot: the server refuses writes.

## When it does not work

| What you see | What to do |
| --- | --- |
| The client says the server failed to start, and `dnx` is not found | Install the .NET 10 SDK or later, restart the client, or give `dnx` with its full path |
| It asks to confirm a download and hangs | Add `--yes` before the `--` |
| `"code": "store_error"` in a tool result | The endpoint is not reachable from this machine. Open it in a browser or run `curl` against it |
| Every question returns no types | The namespace does not match your data. Compare it with the namespace in `describe_schema` |
| A prerelease version is not found | Name the version exactly, such as `AbRdfSuite.Mcp@0.1.0-preview.2` |
| The server prints nothing and the client times out | Run the same command in a terminal with `--help` in place of the store to see its own messages |
