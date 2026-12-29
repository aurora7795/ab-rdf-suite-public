### MCP server: run it with dnx after the release (#270)

| Step | Expected |
| --- | --- |
| On a machine with the .NET 10 SDK or later and no clone of the repository, run `dnx AbRdfSuite.Mcp@<version> --yes -- --file <path to samples/demo.nq>`, then paste `{"jsonrpc":"2.0","id":1,"method":"tools/list"}` and press Enter | The first run downloads the tool; the reply lists `describe_schema`, `run_eql` and `run_sparql` |
| Open https://www.nuget.org/packages/AbRdfSuite.Mcp | The page shows the MCP server package type and its README; the four platform packages exist beside it |
| Open https://registry.modelcontextprotocol.io and search for `ab-rdf-suite` | `io.github.aurora7795/ab-rdf-suite` is listed with the release version |
| Add the server to a client with `claude mcp add abrdf -- dnx AbRdfSuite.Mcp@<version> --yes -- --file <path>` | The client shows the three tools and `describe_schema` answers |
