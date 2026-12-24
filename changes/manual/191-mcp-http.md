### MCP server over HTTP (#191)

| Step | Expected |
| --- | --- |
| Run `abrdf-mcp --file samples/demo.nq --http 8765`, then `curl -s localhost:8765/mcp -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'` | A JSON list of tools |
| Run with `--bind 0.0.0.0` and no `ABRDF_MCP_TOKEN` | It refuses to start and says a token is needed |
| Run with the token set and `--bind 0.0.0.0`; call without the header, then with `Authorization: Bearer <token>` | 401 without it, the tool list with it |
| Add the server to Claude Code with `claude mcp add --transport http abrdf http://127.0.0.1:8765/mcp` | The tools appear and `describe_schema` works |
