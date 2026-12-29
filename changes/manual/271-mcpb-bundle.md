### MCP server: install the Claude Desktop bundle (#271)

| Step | Expected |
| --- | --- |
| On a Mac or Windows PC with Claude Desktop and no .NET SDK, download `AbRdfSuite-mcp-<version>-<your platform>.mcpb` from the release and double-click it | Claude Desktop opens an install window for "AB RDF Suite" with Store and Namespace fields |
| Enter the full path of `samples/demo.nq` as Store, leave Namespace as it is, and install | The extension is listed under Settings, Extensions and switched on. macOS or Windows may warn about an unsigned program the first time; allow it |
| In a new chat ask "What entity types does my store have?" | Claude calls `describe_schema` and lists City, Person and the other demo types |
| Ask a question about the demo data, for example "Which people work for a company in Paris?" | Claude writes EQL, calls `run_eql` and shows rows |
| Edit the extension, set Store to a SPARQL endpoint that is not running, and ask a question | The answer reports an error that mentions the store, not a hang |
