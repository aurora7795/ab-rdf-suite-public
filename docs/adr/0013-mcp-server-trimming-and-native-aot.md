# ADR 0013: Trimming and Native AOT for the MCP server

- Status: accepted
- Date: 2027-01-01

## Context

`abrdf-mcp` is started by an MCP client for each session, and its platform packages are self-contained (#270), so both download size and start-up time matter. Issue #273 asked whether trimming and Native AOT work, given that dotNetRdf is not annotated for trimming.

Measured on 2027-01-01 with .NET 11.0.100 for `linux-x64` (a container with no tuning; the numbers compare the builds, not machines). Start-up is the median of seven runs of a process that answers `initialize` over stdio; memory is the peak resident set after `describe_schema` on `samples/demo.nq`.

| Build | Published folder | Start-up | Peak memory | Works |
| --- | --- | --- | --- | --- |
| Self-contained (until now) | 96 MB | 132 ms | 55 MB | yes |
| ReadyToRun | 106 MB | 43 ms | not measured | yes |
| Trimmed | 31 MB | 300 ms | 41 MB | yes |
| Trimmed and ReadyToRun | 54 MB | 77 ms | not measured | yes |
| Native AOT | 26 MB (single file) | 14 ms | 31 MB | yes, with the fix below |

The `.nupkg` for `linux-x64` shrinks from 43.3 MB to 25.0 MB with trimming and ReadyToRun; the other platforms shrink by about the same share.

What was found:

- Trimming warnings in our code: `System.Text.Json` reflection in the change-set store, and `JsonArray.Add<T>` (including collection expressions) in the MCP server. Both are fixed: the change-set files use a source-generated `JsonSerializerContext`, and the server adds nodes through the non-generic overload.
- dotNetRdf itself raises one IL2104 warning (the library is not trim-annotated). Its `MimeTypeDefinition` creates the parser for a response (SPARQL results, RDF) by reflection. A trimmed build keeps those types and works. Native AOT crashes at the first request to a SPARQL endpoint ("Cannot use Type ... as an Object Parser", because the interfaces of the parser types were removed) until `ILLink.Descriptors.xml` keeps the `VDS.RDF.Parsing` and `VDS.RDF.Writing` types, which brings the AOT binary from 14 MB to 26 MB.
- Trimming alone makes start-up slower, because the precompiled code of the framework is discarded. Trimming needs ReadyToRun next to it.
- Checked on all three builds that matter: MCP handshake, tools, resources and prompts over a local N-Quads file; `propose_change`, `list_changes` and `changes approve`; and `run_sparql` against a stand-in SPARQL endpoint returning JSON and XML results.

## Decision

- The platform packages and the `.mcpb` bundles are published **trimmed and ReadyToRun** (`PublishTrimmed` and `PublishReadyToRun` in `AbRdfSuite.Mcp.csproj` when a runtime identifier is set). Both can be cross-compiled, so the release still packs all four platforms on one Linux runner.
- **Native AOT is not adopted for the packages.** It cannot be cross-compiled, so it would need a build per operating system in the release workflow, and it depends on dotNetRdf internals that the library does not promise to keep. It is recorded here as working on Linux with the descriptor, for a later decision if start-up time becomes a problem.
- `scripts/smoke-mcp-tool.sh` runs against the installed tool in the release workflow. It covers the file path and the endpoint path, the two places a trimming regression would show first.

## Consequences

- Packages and bundles are about 40 percent smaller and start about 40 percent faster.
- New reflection in the server or in Ariadne must be trim-safe. `EnableTrimAnalyzer` reports it while building. Upgrading dotNetRdf needs the smoke script to pass.
- If dotNetRdf adds code that creates types by reflection outside `VDS.RDF.Parsing` and `VDS.RDF.Writing`, the smoke script may not catch it; the descriptor is the place to extend.
