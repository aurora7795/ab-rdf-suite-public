# Backend stores for development

`docker/docker-compose.yml` runs the two SPARQL 1.1 stores the project is tested against: Apache Jena Fuseki (the main
store, see [ADR 0001](adr/0001-reference-triple-store.md)) and Oxigraph (the second store, #25). They have **no
authentication**, so run them on a trusted network only.

## Start and seed

```bash
docker compose -f docker/docker-compose.yml up -d
docker/seed.sh http://localhost:3030 http://localhost:7879
```

`seed.sh` loads `docker/data/test-dataset.ttl` (six entities about early computing, 21 triples) into the default graph of
both stores. It replaces that graph, so it is safe to repeat.

| | Fuseki 6.4 | Oxigraph 0.5 |
| --- | --- | --- |
| Query | `http://HOST:3030/ds/sparql` | `http://HOST:7879/query` |
| Update | `http://HOST:3030/ds/update` | `http://HOST:7879/update` |
| Graph store | `http://HOST:3030/ds/data` | `http://HOST:7879/store` |
| Default graph | the real default graph (not the union) | the real default graph |
| Host port | `FUSEKI_PORT`, default 3030 | `OXIGRAPH_PORT`, default 7879 |

Oxigraph listens on 7878 inside its container. The host port is 7879 because 7878 is a common clash (Radarr uses it).

Data lives in the named volumes `abrdf-fuseki-databases` and `abrdf-oxigraph-data`. They survive `docker compose down`
and a restart (checked: the triple count is the same after `docker compose restart`). To start from nothing:

```bash
docker compose -f docker/docker-compose.yml down --volumes
```

Fuseki's configuration is `docker/fuseki/ds.ttl`: one TDB2 dataset called `ds` with query, update and graph store
endpoints. It replaces the image's own dataset, which is TDB1 with a text index and a default graph that is the union of
all graphs; that would change what a query without `GRAPH` returns. The image prints a random admin password for the
Fuseki admin API on first start. It is not needed for the endpoints above.

## Where it runs now

The stack is deployed on a home server from `~/abrdf-backend`, with containers `abrdf-fuseki` and
`abrdf-oxigraph` (restart policy `unless-stopped`):

- Fuseki: `http://fuseki.example:3030/ds/sparql`, update `http://fuseki.example:3030/ds/update`
- Oxigraph: `http://oxigraph.example:7879/query`, update `http://oxigraph.example:7879/update`

Other containers on that machine were not touched.

## Live tests

Tests that talk to real stores (`LiveStoreTests` in `tests/AbRdfSuite.Ariadne.Tests/Live`) find their stores in this order:

1. **Environment variables**, which point the tests at a store you already run (for example the one above, with your own host name):

   ```bash
   export ABRDF_LIVE_FUSEKI=http://fuseki.example:3030/ds
   export ABRDF_LIVE_OXIGRAPH=http://oxigraph.example:7879
   dotnet test AbRdfSuite.slnx --filter "FullyQualifiedName~Live"
   ```

2. **Docker containers**, started automatically with Testcontainers when no variable is set and Docker is detected.
   Fuseki (`secoresearch/fuseki:6.4.0`, with `docker/fuseki/ds.ttl`) and Oxigraph (`ghcr.io/oxigraph/oxigraph:0.5.14`)
   start once per test run on random ports and are removed afterwards. Nothing but Docker is needed:

   ```bash
   dotnet test AbRdfSuite.slnx --filter "FullyQualifiedName~Live"
   ```

   Docker is detected through `DOCKER_HOST` or the Docker socket on Linux and macOS. On Windows, where Docker often runs
   Windows containers, set `ABRDF_TESTCONTAINERS=1` to opt in; `ABRDF_TESTCONTAINERS=0` switches containers off
   everywhere.

3. Otherwise the live tests are skipped, so a plain `dotnet test` stays offline.

They cover the SPARQL connector (insert, select, ask, delete, named graphs, error mapping) and the Ariadne EQL path
(types, entities, links, searches, transactions), on both stores. Each test works in its own namespace and removes what
it wrote. CI runs them on the Linux runner against both containers. The client tests in `AbRdfSuite.AppCore.Tests`
(what the Morse and RobinSPARQL windows do) use the same containers.

**Conformance (#25):** the same live suite passes unchanged on Fuseki 6.4 and Oxigraph 0.5.14, in CI on every push. No
store-specific deviations were needed in the tests or in Ariadne.
