# Testing

Run everything with `dotnet test AbRdfSuite.slnx`. Tests need no server: they run on an in-process SPARQL 1.1 engine.
Tests that use real stores (Fuseki, Oxigraph) start them in Docker automatically, see [backend.md](backend.md).

## Fixtures

- **`InMemoryStoreConnector`** (`tests/AbRdfSuite.Ariadne.Tests/Support`): an `IStoreConnector` over dotNetRDF's in-memory
  SPARQL 1.1 engine. Every generated update and query is executed for real, so tests check behaviour and valid SPARQL,
  not just strings. Each test class creates its own store.
- **Search fixture** (`NetworkSearchTests.InitializeAsync`): two entity types (`Person` with `name`, `age`, `born`;
  `Vehicle` with `make`), a directional link type `owns` (Person to Vehicle) and a non-directional link type `knows`
  (Person to Person). Four entities and three links:

  | Entity | Type | Attributes |
  | --- | --- | --- |
  | `e1` Ann | Person | age 30, born 1990-05-17T08:30 |
  | `e2` Bob | Person | age 20 |
  | `e3` Cat | Person | age 45 |
  | `e4` Ford | Vehicle | make Ford |

  Links: Ann `owns` Ford, Ann `knows` Bob, Bob `knows` Cat. Ann to Cat is therefore two `knows` hops apart, which is
  what the elastic-link tests rely on.
- **Tabular search fixture** (`TabularSearchServiceTests.SeedAsync`): a `Person` type with typed attributes, used for the
  operator, typing and injection tests.
- **Golden files** (`tests/golden`): the legacy EQL parser's exact output for 46 statements, checked by `GoldenEqlTests`.

## What covers what

| Area | Tests | Notes |
| --- | --- | --- |
| DDL: entity, link and attribute types (#21) | `Ddl/DdlServiceTests` (30) | Create, delete, rename, alter, bind, unbind, domain changes, data-type changes, injection, every update parsed as SPARQL 1.1 |
| DML: entities, attributes, links (#22) | `Dml/DmlServiceTests` (19) | Domain and range checks, duplicate and symmetric links, deletes, injection |
| Transactions and rollback (#22) | `Transactions/StoreTransactionTests` (9) | Buffered until commit, rollback sends nothing, failed commit keeps the buffer, nesting rejected |
| Tabular search (#23) | `Search/TabularSearchServiceTests` (16) | Operators, typed comparisons, wildcard, snapshot of the generated query |
| Network search (#23) | `NetworkSearch/NetworkSearchTests` (13) | Fixed directional, non-directional and elastic links, wildcards, attribute conditions |
| EQL to SPARQL (#32) | `Eql/GoldenSparqlTests` | Every golden statement runs end to end and each query and update is parsed as SPARQL 1.1 by dotNetRDF; the same script runs live on both stores |
| Live stores | `Live/LiveStoreTests`, `AppCore.Tests/LiveClientTests` | Fuseki and Oxigraph in Docker |

### The legacy `AriadneUnitTests`

The legacy tests needed a live Virtuoso server with hard-coded connection details and could not be built on current
tooling (they are not part of this repository). Their cases map to the new tests as follows:

| Legacy test | Covered by |
| --- | --- |
| `addAttributeTypeToDbTest`, `deleteAttributeTypeTest` | `AddEntityType_StoresClassLabelAndAttributeTypes...`, `DeleteEntityType_DeletesAttributeTypeUsedByOnlyThatEntityType` |
| `addDomainToAttributeTypeTest`, `removeDomainFromAttributeTypeTest` | `AddDomain_IsIdempotent`, `RemoveDomain_DeletesAttributeValuesButKeepsTheEntity` |
| `attributeTypeBoundToMultipleDomainsTest_*` | `DeleteEntityType_DeletesAttributeTypeUsedByOnlyThatEntityType`, `AddEntityType_BindsExistingAttributeType...` |
| `getAttributeTypesForEntTypeTest`, `entityTypeExistsTest_*` | `Describe/DescribeServiceTests`, `AddEntityType_TwiceThrows` |
| `addEntityToDbTest`, `deleteEntityFromDbTest` | `AddEntity_*`, `DeleteEntity_RemovesItsLinksAndStatementsButNotOthers` |
| `UIDExistsInDBTest_*`, `getNewEntityIDTest`, `getDataTypeFromDBTest` | `GetById_*`, `DefaultUidFactoryProducesDistinctGuids`, typed attributes in `AddEntity_StoresTypeLabelAndTypedAttributesInOneUpdate` |
| `linkExistsInDbTest*`, `deleteLinkFromDbTest`, `getFromLinksForUIDTest`, `getToLinksForUIDTest` | `AddLink_TwiceThrowsDuplicateLinkWithTheLink`, `AddLink_StoresTheLinkAndListsItBothWays`, `DeleteLink_RemovesOnlyThatLink` |

## Which operating systems CI runs on

Every pull request builds and tests on Linux and Windows. macOS runs nightly, on version tags and on demand
(`.github/workflows/macos.yml`), because its runner often queues for a quarter of an hour and would otherwise delay every
merge. If you change something platform-specific (file paths, the credential store, windowing), start the **macOS**
workflow by hand from the Actions tab before merging, or run `dotnet test AbRdfSuite.slnx` on a Mac.
