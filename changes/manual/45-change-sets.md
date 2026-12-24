### Change sets: propose, then approve against a real store (#45)

| Step | Expected |
| --- | --- |
| Start `abrdf-mcp --endpoint <query url> --update-endpoint <update url> --changes ./changes --namespace <iri>` in an MCP client and ask the agent to add an entity with `propose_change` | The agent gets an id and the SPARQL Update; the store has not changed |
| Run `abrdf-mcp changes show <id> --changes ./changes` | The EQL and the SPARQL Update are shown |
| Run `abrdf-mcp changes approve <id> --changes ./changes --endpoint <query url> --update-endpoint <update url>` | The entity now exists in the store; `list_changes` shows the set as approved |
| Propose another change and reject it | The store is unchanged; `list_changes` shows it as rejected with the reason |
