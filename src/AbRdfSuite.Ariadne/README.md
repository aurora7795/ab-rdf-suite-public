# AbRdfSuite.Ariadne

Ariadne is an entity and link layer over SPARQL 1.1 triple stores. Define entity types, link types and attributes, create and change data, and search it as tables or networks. All store access goes through the SPARQL 1.1 Protocol, so any conforming store works, for example Apache Jena Fuseki or Oxigraph. It can also run in process on dotNetRDF.

The package also contains the EQL (Entity Query Language) parser and its translator to SPARQL.

## Install

```text
dotnet add package AbRdfSuite.Ariadne --prerelease
```

Targets `net10.0` and `net11.0`. The package is pre-1.0: the public API can still change between `0.x` releases.

## Example

```csharp
using AbRdfSuite.Ariadne.Connectors;

using var http = new HttpClient();
IStoreConnector store = new SparqlHttpConnector(http,
    new Uri("http://localhost:3030/ds/sparql"),
    new Uri("http://localhost:3030/ds/update"));
var result = await store.QueryAsync("SELECT * WHERE { ?s ?p ?o } LIMIT 10");
```

## Import and export

`RdfTransfer` reads a Turtle, N-Quads or JSON-LD document into a store and writes the data of an entity type, or a whole graph, back out:

```csharp
using AbRdfSuite.Ariadne.Transfer;

var transfer = new RdfTransfer(store);
await transfer.ImportAsync(File.ReadAllText("people.ttl"), RdfFormat.Turtle, graph: new Uri("http://example.org/people"));
var json = await transfer.ExportEntitiesAsync("http://example.org/ont#", "Person", RdfFormat.JsonLd);
```

Export needs a connector that can run CONSTRUCT queries (`IGraphQueryConnector`; both built-in connectors can).

## Change sets

`ChangeSetService` stages edits for a person to review instead of applying them. `StageAsync` runs EQL against the store but captures the SPARQL Update it generates; nothing is sent. The `ChangeSet` holds the EQL, what each statement does and the update. `ApproveAsync` sends it as one request, `RejectAsync` discards it. Keep them in memory (`InMemoryChangeSetStore`) or as JSON files (`FileChangeSetStore`) that another process, such as the MCP server or Morse, can share.

```csharp
using var changes = new ChangeSetService(store, new FileChangeSetStore("changes"), defaultNamespace: "http://example.org/demo#");
var set = await changes.StageAsync("CREATE ENTITY Person (name 'Ada', age 36);", "Add Ada", "my-agent");
await changes.ApproveAsync(set.Id, "reviewer"); // or RejectAsync
```

## Drafting EQL with a model

`EqlPrompt.BuildAsync` writes a prompt for a model from a store's schema, the EQL grammar and worked examples; `EqlPrompt.QueryFrom` takes the query out of the reply. The model sits behind `IQueryDrafter` (`CommandQueryDrafter` runs a command such as `ollama run llama3`; `ChatCompletionsQueryDrafter` talks to a server with the common chat-completions API), so no vendor or key is built in. Parse and read what comes back before running it; the Morse client does this and asks for a second confirmation when a draft would change data.

```csharp
var prompt = await EqlPrompt.BuildAsync(new DescribeService(store), "http://example.org/demo#", "Who is older than 40?");
var eql = EqlPrompt.QueryFrom(await drafter.DraftAsync(prompt));
```

## Links

- [Repository](https://github.com/aurora7795/ab-rdf-suite-public) with the full API outline in `docs/api-outline.md` and the EQL grammar in `docs/eql-grammar.md`
- Licence: MIT
