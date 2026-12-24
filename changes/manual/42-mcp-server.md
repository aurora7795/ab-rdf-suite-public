### MCP server: connect a client to a real store (#42)

| Step | Expected |
| --- | --- |
| Register `abrdf-mcp --endpoint <your Fuseki or Oxigraph query URL> --namespace <iri>` as a stdio server in an MCP client (see `src/AbRdfSuite.Mcp/README.md`) | The client lists three tools: `describe_schema`, `run_eql`, `run_sparql` |
| Ask the client for the schema, then a `SELECT` over one type | Types, attributes and rows come back |
| Ask it to delete an entity | The call is refused as read-only and the data is unchanged |
