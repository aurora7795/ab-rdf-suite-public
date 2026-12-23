# Getting started

This page takes you from nothing to a running Morse with data on screen, then shows how to connect your own triple
store. It works the same on Windows, macOS and Linux.

## 1. Install the .NET 11 SDK

Download it from <https://dotnet.microsoft.com/download> or use your package manager, then check:

```bash
dotnet --version
```

The output should start with `11`.

## 2. Get the code and run Morse

```bash
git clone https://github.com/aurora7795/ab-rdf-suite-public.git
cd ab-rdf-suite-public
dotnet run --project src/AbRdfSuite.Morse
```

Run these from the repository folder. The first run restores packages and takes a minute. RobinSPARQL, the SPARQL
workbench, starts the same way with `src/AbRdfSuite.RobinSparql`.

## 3. Open the demo data

You do not need a triple store to look around. In Morse press **Demo** in the connection manager, then **Save** and
**Connect**. Morse copies a small company network (cities, companies, projects and people) to your application data
folder and uses it as a file-backed store. Your changes never touch the originals in `samples/`.

Next, follow the [demo walkthrough](demo-walkthrough.md).

## 4. Connect your own store

Morse and RobinSPARQL talk to any SPARQL 1.1 endpoint. You need a query endpoint and an update endpoint, often the same
URL. To try it with a real store, start Fuseki and Oxigraph in Docker (they have no authentication, so keep them local):

```bash
docker compose -f docker/docker-compose.yml up -d
docker/seed.sh http://localhost:3030 http://localhost:7879
```

Then in the connection manager use, for Fuseki:

| Field | Value |
| --- | --- |
| Query endpoint | `http://localhost:3030/ds/sparql` |
| Update endpoint | `http://localhost:3030/ds/update` |

[connecting-stores.md](connecting-stores.md) lists the endpoints for Oxigraph, GraphDB and Virtuoso.
Credentials are kept in the operating system's credential store, never in a connection profile
([credentials.md](credentials.md)). You can also give a `.nq` or `.nt` file path instead of a URL.

## 5. Learn EQL

EQL is the language the Search, EQL and Types tabs use. A first query on the demo data:

```sql
SELECT name FROM Person WHERE age > 40;
```

The grammar and more examples are in [eql-grammar.md](eql-grammar.md).

## 6. Build and test from source

```bash
dotnet build AbRdfSuite.slnx
dotnet test AbRdfSuite.slnx
```

Tests need no server. See [testing.md](testing.md), and [CONTRIBUTING.md](../CONTRIBUTING.md) if you want to change
something.

## If something does not work

- `dotnet --version` is not 11: install the .NET 11 SDK; `global.json` pins it.
- Morse starts but cannot connect: check the endpoint URLs and that the store is running.
- Anything else: [open an issue](https://github.com/aurora7795/ab-rdf-suite-public/issues/new/choose) with your OS and
  the steps.
