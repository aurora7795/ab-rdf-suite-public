# Connecting to a triple store

Ariadne talks to stores only through the SPARQL 1.1 Protocol over HTTP ([ADR 0001](adr/0001-reference-triple-store.md)),
so any conforming store works. You need a **query endpoint** and an **update endpoint**; they are often the same URL.

| Store | Query endpoint | Update endpoint | Status |
| --- | --- | --- | --- |
| Apache Jena Fuseki | `http://HOST:3030/DATASET/sparql` | `http://HOST:3030/DATASET/update` | Tested in CI |
| Oxigraph | `http://HOST:7878/query` | `http://HOST:7878/update` | Tested in CI |
| GraphDB | `http://HOST:7200/repositories/REPO` | `http://HOST:7200/repositories/REPO/statements` | Best effort, not tested |
| OpenLink Virtuoso | `http://HOST:8890/sparql` | `http://HOST:8890/sparql-auth` | Best effort, not tested |

Notes for the stores that are not tested in CI (check your version's documentation, these paths are the usual defaults):

- **GraphDB** (the successor of OWLIM): use the repository URL from the GraphDB workbench. Updates go to the
  `/statements` sub-path of the repository. The old OWLIM/Sesame-specific connector is gone; the generic connector
  covers it.
- **Virtuoso**: queries work on `/sparql`. Updates need an account with the `SPARQL_UPDATE` role and the authenticated
  endpoint `/sparql-auth`, which uses HTTP digest authentication. The old ADO.NET connector (port 1111) is gone; nothing
  in Ariadne uses Virtuoso-only features.

Credentials are never stored in a connection profile: they come from the credential store (see
[credentials.md](credentials.md)).

## A local file instead of a server

Morse (and `ConnectionProfile.ForFile` in `AppCore`) can use one file as the store, with no server. Give the file path
where an endpoint URL goes. The data is held in memory by dotNetRDF and the file is rewritten as N-Quads after every
update, so a file that was N-Triples becomes N-Quads once you change something. It suits demos and small data; it
is not a replacement for a store with several users.

In RobinSPARQL a query on a file also matches the triples in named graphs without a `GRAPH` clause, as the demo file keeps
everything in one. Updates, and the queries Morse makes, follow the SPARQL rule that the default graph holds only the
triples outside named graphs.
