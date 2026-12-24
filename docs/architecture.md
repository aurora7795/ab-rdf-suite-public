# Architecture

AB RDF Suite is a layered set of .NET libraries and apps. Everything talks to a triple store over the standard SPARQL 1.1
Protocol, so the store is replaceable ([ADR 0001](adr/0001-reference-triple-store.md)).

```mermaid
flowchart TB
    subgraph Clients
        Morse["Morse<br/>entity and link explorer"]
        Robin["RobinSPARQL<br/>SPARQL workbench"]
        Mcp["MCP server<br/>read-only, stdio"]
    end
    Ui["Ui<br/>shared Avalonia theme and controls"]
    App["AppCore<br/>connections, settings, view files, assistant"]
    Ariadne["Ariadne<br/>entities, links, DDL, DML, EQL, search, SHACL"]
    Store[("Any SPARQL 1.1 store<br/>Fuseki, Oxigraph, in-process file")]

    Morse --> Ui
    Robin --> Ui
    Morse --> App
    Robin --> App
    App --> Ariadne
    Mcp --> Ariadne
    Ariadne -->|SPARQL Protocol| Store
```

## Projects

| Project | Role |
| --- | --- |
| `AbRdfSuite.Ariadne` | The library. Maps entity types, link types and attributes onto RDF and SPARQL. See the [API outline](api-outline.md). |
| `AbRdfSuite.AppCore` | UI-independent application logic shared by both desktop apps. |
| `AbRdfSuite.Ui` | The shared design system: tokens, styles and controls ([UI style rules](ui-style.md)). |
| `AbRdfSuite.Morse` | Desktop app to draw, search and edit your data as a network. |
| `AbRdfSuite.RobinSparql` | Desktop SPARQL workbench. |
| `AbRdfSuite.Mcp` | Read-only MCP server that gives an AI client the schema and bounded queries. |

## From EQL to the store

```mermaid
sequenceDiagram
    participant U as User or assistant
    participant P as EqlParser
    participant X as EqlExecutor
    participant C as IStoreConnector
    participant S as Triple store
    U->>P: EQL text
    P->>X: syntax tree
    X->>X: build SPARQL query or update
    X->>C: query or update
    C->>S: SPARQL Protocol over HTTP
    S-->>C: results
    C-->>U: tabular or network result
```

EQL runs straight from a syntax tree rather than through XML ([ADR 0009](adr/0009-eql-direct-compilation.md)). The
grammar is in [EQL grammar](eql-grammar.md). Changes proposed by the assistant are reviewed in Morse before they are
applied ([assistant](assistant.md)).

## Further reading

- [Architecture decision records](adr/README.md)
- [Connecting to a store](connecting-stores.md)
