### MCP server: trimmed build works on each platform (#273)

| Step | Expected |
| --- | --- |
| Install the tool from the release packages on Windows, then run `abrdf-mcp --file samples/demo.nq` and send an `initialize` request (or add it to Claude Desktop) | It answers; the tools `describe_schema`, `run_eql` and `run_sparql` are listed and work |
| On macOS (Apple silicon), start the `.mcpb` bundle in Claude Desktop and ask for the schema of a running Fuseki or Oxigraph | The schema is listed; no crash or missing-type error in the log |
