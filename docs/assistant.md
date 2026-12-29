# Ask in English: the EQL assistant

The EQL tab of Morse has an **Ask in English** panel (#19). You type a question, a language model drafts EQL for it, and you read the EQL before anything runs.

## What happens

1. **Draft EQL.** Morse builds one prompt from your store's schema (the entity types, their attributes and the link types), the EQL grammar and 26 worked examples, and sends it to the model you chose. This is the same material the MCP server hands to an agent (`write_eql`, see the [MCP server](../src/AbRdfSuite.Mcp/README.md) and [Connect an AI client](mcp-clients.md)).
2. **Read it.** The reply is shown in the panel and checked with the EQL parser. A draft that does not parse says where, and cannot run.
3. **Run it.** **Run draft** runs the text as shown (you can edit it first) and the results appear in the Results tab with the SPARQL it generated. **Copy to editor** moves it to the editor instead.
4. **Changes need a second yes.** A draft that would create, change or delete data or types shows a tick box, *This draft would change data or types. I have read it and want it to run.* Run stays off until it is ticked, and editing the draft clears the tick. The model is asked not to write changes unless you asked for one, but the tick box is the guard.

Nothing the model returns runs by itself. The model has no access to the store: it only gets the prompt and returns text.

## Choosing a model

No vendor or key is built in. Under **Settings** choose one of:

| Setting | Use it for | Example |
| --- | --- | --- |
| Command | Anything with a command line: the prompt arrives on standard input and the reply is read from standard output, run through your shell | `ollama run llama3`, `claude -p` |
| Server and model | A server with the common `/chat/completions` API, local (Ollama, LM Studio, llama.cpp, vLLM) or hosted | `http://localhost:11434/v1` and `llama3` |

A hosted server may need a key. It is read from the `ABRDF_ASSISTANT_KEY` environment variable, sent only as a bearer token to that server, and never written to settings. With a local model nothing leaves your machine; with a hosted one the prompt (your schema and your question, not your data) goes to that service.

If both are set, the server is used.

## From code

The pieces are in `AbRdfSuite.Ariadne.Assist` and do not depend on the client: `EqlPrompt.BuildAsync` writes the prompt for a store, `EqlPrompt.QueryFrom` takes the query out of a reply, and `IQueryDrafter` is the interface a model sits behind (`CommandQueryDrafter` and `ChatCompletionsQueryDrafter` are provided; write your own for another API).

## How good is it

That depends on the model, so measure it: the [evaluation harness](eval.md) asks a model 58 questions about the demo dataset with this same prompt and scores the answers by the rows they return. With a small local model (gemma4:e4b, 9.5 GB, one attempt each) 54 of 58 were right, all four misses were searches over several links; raw SPARQL with a comparable prompt got none. The [results folder](eval-results/) has every query.
