# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Fixed

- Morse on Linux: tool tips and menus are drawn inside the window instead of in windows of their own. Under some compositors (Hyprland with blur) the entity tool tip appeared as a huge blurred window over the app and the click on the entity was lost.
- Removed a private LAN address from the docs and tests (placeholders such as `http://fuseki.example:3030` now); a new CI check, `scripts/check-private-hosts.sh`, fails on private IPv4 addresses, internal host names and absolute home paths in tracked files (#66; whether to rewrite git history is #67).
- Morse: links between the same two entities are drawn side by side instead of on top of each other, so each can be read and selected, on the canvas and in SVG export (part of #39).
- Morse: the Reports tab says which entity is selected, keeps its buttons disabled until one is, says when nothing is found, and re-runs the last report when you select another entity on the Canvas (#162).
- Morse: the entity and link dialogs have a fixed, sensible size, are never maximised, scroll when long and open centred on the main window; on Windows the edit dialog had opened full size and hidden the main window (#158).
- Morse: text on canvas boxes and graph boxes follows the light or dark theme, and EQL highlighting is readable in dark mode (#151).
- Morse: editing an entity's name updates its label when the label was made from the name; the canvas stays at the top left when it is smaller than its pane; the view name is shown when a view is saved; the Recent views list shows file names; the empty canvas says how to add entities; choosing Demo opens the demo view when you connect.
- The Morse and RobinSPARQL UI tests reported success whatever happened inside them; they now fail when an assertion fails (and Morse's draw with Skia, so PNG export and screenshots are real).
- The canvas layout leaves room for the boxes as drawn, so they no longer overlap.
- Morse: the last tab of each kind (Overview, Canvas, Search, Reports, EQL, Types) can no longer be closed; the close button, menu item and middle-click only work while another tab of that kind is open (#131).
- Morse: on the connection screen Connect, Test and Save no longer sit on top of Import RDF, Open file, New file and Demo: they are two rows, and the second wraps in a narrow window (#140).
- Morse and RobinSPARQL: page toolbars scroll sideways in narrow windows instead of wrapping into a tall column that left the canvas almost no room (#146).
- Morse and RobinSPARQL: the windows now have a minimum size, so panels can no longer be squeezed on top of each other (#147).
- RobinSPARQL: the top bar no longer overprints itself in narrow windows; the connection chip trims the endpoint and the Graph IRI box is narrower (#148).
- RobinSPARQL: the editor toolbar fits one row in the smallest window (Comment and Uncomment read "# +" and "# −"), and the connection form stays a readable width in wide windows (#149).
- Morse: the Search tab's columns can no longer overlap, and the form's scrollbar stays visible so the Links section can be found (#150).
- Morse: in Reports and Search results the link filters and inspector scroll instead of drawing over the Expand, Show all and Reset buttons (#151).
- Morse: the Canvas types pane button reads "Default colour" so the text is no longer clipped (#152).
- RobinSPARQL: a PREFIX or BASE prologue on the same line as the statement no longer hides CONSTRUCT, DESCRIBE or an update (#155).
- RobinSPARQL: a LOAD from an unreachable address shows an error instead of throwing out of the run (#156).
- Morse: the "Who owns it" report no longer lists the selected entity as one of its own owners (#157).
- A type with attributes can be created inside a transaction, and a statement that fails inside one leaves nothing behind (#158).
- A search for an unknown or wrongly cased entity type now says which type does not exist (#159).
- RobinSPARQL: queries on a file connection now also match named graphs, so the demo data is found without a GRAPH clause (#160).
- Morse: deleting an entity type or a link type on the Types tab now asks first and says how many entities and links go with it (#161).
- Morse and RobinSPARQL: deleting a saved connection now asks first (#164).
- Live tests no longer leave data behind on a shared store or fail when it already holds other types, and a live test now covers the search builder and reports on Fuseki and Oxigraph (#171).
- MCP server: a wrong entity type or attribute name in `run_eql` ended the whole session with an unhandled exception; it is now an error result that lists the known types, and one bad request can no longer end the stdio loop (found by the evaluation harness, #47).
- MCP `describe_schema` reported link directionality the wrong way round; `directional` is now true for directional link types (#42).
- Morse: at the smallest window size the toolbar's scrollbar now has its own row instead of being drawn over the Canvas buttons (#168).
- Morse: the EQL data type colour is darker on the light theme to meet the contrast minimum, and the contrast check now covers the editor syntax colours (#182).
- EQL: `DESCRIBE ATTRIBUTE name` now looks the attribute up in the session namespace instead of the fixed legacy namespace `http://morsedata.com/`, so attributes created with a bare name can be described (#188).
- Morse: EQL keywords, data types and strings keep their light-theme colours after the editor has been shown in the dark theme, so they meet 4.5:1 contrast on the light background (#199).
- An unreadable `workspace.json` or Windows `credentials.dat` is copied to `<name>.unreadable` before the next save can overwrite it, so a damaged file no longer loses every saved connection or secret (#204).
- Morse canvas: a store timeout while adding, linking or dropping an entity now shows an error in the status line, and drag and drop failures no longer escape the event handlers (#206).
- The macOS Keychain store no longer passes the password as a command-line argument; it goes in through standard input, and the stored value is read back to confirm it (#207). Credential tools that print a lot, or never exit, no longer hang the caller: output is drained while input is written, and a tool is killed after 30 seconds (#208).
- MCP: the read-only guard no longer misses a `SERVICE` clause that follows an IRI containing `#` on the same line (#209).
- The search builder writes a value such as `1,000` or `1,5` in quotes in its EQL, so the statement is no longer broken by the comma (#216).
- A store, endpoint or model that does not answer in time is reported as a timeout in the SPARQL workbench, the connection test, the EQL tab and the query assistant, instead of "Cancelled." (#218).
- A network search refuses an elastic link of more than 10 hops (or elastic links that would plan more than 1000 queries) with a clear error, and a hop count that is not a number is an Ariadne error instead of a crash (#221).
- `CREATE ENTITY` leaves out an empty value of a number, date or boolean attribute, so copying a search row with `QUERYAS` no longer writes an invalid empty typed value for an attribute the original did not have (#223).
- A failed save of the open tabs, connections or layout (disk full, read-only profile folder, a locked file) is logged instead of ending the app after a query has run (#226).
- Testing or running a query on a local file connection whose file is damaged or locked reports the error instead of ending the app (#228).
- Approving a change set no longer ends the client when the store times out: it says the result is not confirmed and keeps the change set pending; the preview of a change set also reports store errors instead of staying blank (#232).
- The Reports, Types and Search tabs report a store timeout in their status line instead of ending the client (#234).
- Entities whose IRI is a `urn:` IRI are found again when a saved view is opened, results are added to the canvas or a report is run, and a store timeout during triple export is reported instead of ending the client (#236).
- A store that does not answer while an RDF file is imported or exported is reported in the status line instead of ending the client (#240).
- Exporting results to a file the client cannot write (read-only, locked or full disk) shows the reason in the status line instead of ending RobinSPARQL (#246).
- A store that does not answer while a Morse entity type picture is set, cleared or synchronised is reported in the status line instead of ending the client (#248).
- A run history file that cannot be written is reported instead of failing the run, delete or clear action (#250).
- `CREATE DIRECTIONAL_LINK_TYPE` and `CREATE NON_DIRECTIONAL_LINK_TYPE` stored the direction the wrong way round: a directional link type was saved as symmetric (holding in both directions) and a non-directional one as one-way, the opposite of the Types tab and ALTER ... MODIFY_DIRECTIONALITY. New link types now match them (#252). Link types already created through EQL before this change may be stored the wrong way round and are not changed. To check one, open it in the Types tab (or run `DESCRIBE LINK_TYPE name;`) and compare its directionality with what you meant; to correct it, run `ALTER LINK_TYPE name MODIFY_DIRECTIONALITY DIRECTIONAL;` or `NON_DIRECTIONAL;`.

### Added

- Import and export RDF in the clients: RobinSPARQL has Import RDF… and Export RDF… (with a graph box) and Morse has Import RDF… on the connection screen and Export type data… on the Types tab, for Turtle, N-Quads and JSON-LD by file extension. A file that does not parse reports the error and changes nothing (#76). A JSON-LD syntax error now surfaces as a parse error like the other formats.
- The Types page can set the colour of an entity type, as the Canvas list already could.
- Query parameters in scripts: a search or `CREATE ENTITY` named with `QUERYAS %p` keeps its rows, and a later statement that uses `%p.column` (or `%p.UID`; use `SELECT *` to get the UID) runs once per row. Several aliases are joined row by row (an alias with one row serves every row); a search with no rows skips the statement and says so; aliases last until the transaction ends (outside a transaction, until the script ends); one statement runs at most 1,000 times (`AriadneSession.MaxParameterRows`). Unknown aliases and columns are left as written, so the store answers as before (#30).
Empty states on Search and Reports: before the first run the result area says what to do instead of staying blank.
Choose a colour for an entity type: pick one of the eight palette colours in the Canvas type list; it shows on the canvas, swatches, Search, Reports and the SVG export, is kept between runs and can be reset (#99).
Visual regression check: CI compares the Morse Canvas and Search screens and the RobinSPARQL window, in both themes, with stored pictures (`tests/ui-golden`, update with `scripts/update-golden.sh`); `docs/ui-style.md` is the style guide and CI rejects hard-coded colours in views (#86).
RobinSPARQL uses the shared look: top bar with the connection chip, Run as the one accent button, readable syntax names, a status bar, and syntax colours that stay readable in dark and light (they were stuck on the dark values after a theme change) (#84).
Shared inspector and empty states (Morse): a styled properties inspector on the Canvas and Graph, a useful Overview card and a friendly empty EQL results area (#83).
- Morse: a redesigned connection screen: saved connections in a titled panel with a short description each (file name or host and path, not the raw path), a form with a visible label on every field, Connect as the one accent button with Test and Save beside it, and Open file, New file and Demo as quiet buttons (#82, stage 5 of docs/ui-design.md).
- UI: the Search, Reports, EQL and Types pages use the shared toolbar and panels: Search, Run and Save are the one accent button on their page, Delete type is a danger button, the form fields on Types have visible labels, and fixed column widths are proportional (#81, stage 4b of docs/ui-design.md).
- UI: shared `PageToolbar` and `PagePanel` controls (grouped actions left, file and export right, wrapping instead of clipping), and the Morse Canvas page uses them: Add entity is the one primary button, Delete is a danger button, icons with tooltips replace words, the entity types and properties sit in titled panels (#81, stage 4a of docs/ui-design.md).
- Morse: a shell around the tabs: a top bar with the connection chip (name, endpoint, green dot; click for the Overview) and the window actions, a left rail (Canvas, Search, Reports, EQL, Types) that shows the first tab of that kind or opens one, and a status bar at the bottom with the status line and the connection name. The tabs stay for several documents of a kind (#80, stage 3 of docs/ui-design.md).
- UI: one curated, theme-aware colour per entity type (`EntityPalette`, eight hues; Person purple, Company teal, Project blue, City green) used for canvas boxes, the type list swatches, the search pattern and the SVG export; the old generated colours are gone (#79, stage 2 of docs/ui-design.md).
- UI: the shared design system restyles every standard control in Morse and RobinSPARQL from tokens: Inter at 13px, 28px controls, button classes `primary`, `ghost` and `danger`, inputs, lists, compact tabs, data grids, splitters, scroll bars and tooltips, in both themes. `scripts/check-contrast.py` checks every text and icon pair against WCAG AA and runs in CI; a few token values were adjusted to pass (#78, stage 1 of docs/ui-design.md).
- Docs: the GUI design review as [docs/ui-design.md](docs/ui-design.md) (workspace shell, shared design system, staged plan, decisions) and ADR 0011; the work is tracked in #77 to #86 (#87).
- RobinSPARQL: Open… and Save… load a query or RDF file into the editor (the syntax follows the extension: `.rq`, `.ru`, `.ttl`, `.nt` and so on) and save the editor text to a file (#32).
- UI: the new `AbRdfSuite.Ui` project holds the shared design tokens (Light and Dark colour sets, spacing, radii, font sizes, the curated entity-type colours), bundled Inter, 26 outline icons and an `Icon` control; Morse and RobinSPARQL include it from `App.axaml`. Nothing in the views changes yet (#77, stage 0 of docs/ui-design.md).
- `docs/dependency-audit.md`: every direct dependency with its licence and verdict, how CI enforces the licence allowlist, and what became of the legacy binaries (#22).
- Ariadne: `RdfTransfer` imports a Turtle, N-Quads or JSON-LD document into a graph and exports the data of an entity type, or a graph, in the same three syntaxes. Documents with blank nodes go in one request so the nodes stay joined; others go in batches. Round-trip tests cover every format. Menu entries in the clients are a follow-up (#20).
- RobinSPARQL: a History window lists every run with its time, connection, outcome and run time (failed and cancelled runs too), searchable by statement, connection or result, with Open (back into the editor, on the same connection) and Delete. Runs are kept in `run-history.json` and capped by the history size setting (#38).
- RobinSPARQL: a connection can have a user name and password (HTTP Basic). The password goes to the credential store (the environment variable `ABRDF_SECRET_<KEY>` or memory for the session), never to the connections file; it is carried over when a connection is renamed and removed when it is deleted. `WorkbenchPool` in `AppCore` opens connections through `ConnectionFactory` as Morse does (#34).
- `UPDATE ENTITY ... WHERE` and `DELETE ENTITY ... WHERE` work, in EQL and in the XML form: the Where clause runs as a tabular search for the UIDs, then each entity is updated or deleted (with its links). The answer says how many entities changed. A statement with no Where clause is refused (#31).
- RobinSPARQL: SELECT and ASK results can be viewed and exported as SPARQL Results XML and JSON, with IRIs, literals, languages, datatypes and blank nodes kept typed. `QueryResult` and `WorkbenchResult` carry the typed `SparqlResultSet` (#53).
- EQL runs straight from a syntax tree, with no XML in between (#32, [ADR 0009](docs/adr/0009-eql-direct-compilation.md)). `EqlParser.ParseStatement` returns a typed tree (`EqlStatement` and its records); `EqlExecutor` and `AriadneSession.ExecuteAsync(EqlStatement)` run it; `EqlXmlWriter` writes the legacy XML from it, byte for byte as before (all 46 golden files pass unchanged). `AriadneSession` now runs EQL from the tree whenever its translator is an `IEqlCompiler`, which `EqlTranslator` is, so existing code moves to the direct path with no change; a translator that is only an `IEqlTranslator` still goes through XML, and `AriadneXmlExecutor` still runs XML. Both paths share one set of operations, and tests run the golden statements and a 90-statement script by each path and require identical SPARQL and answers.
- NuGet release pipeline: the package version comes from a `vX.Y.Z[-preview.N]` git tag (MinVer), a dry-run workflow packs and verifies the package on pull requests, and a tag publishes to nuget.org with trusted publishing and creates a GitHub Release with notes from this changelog (ADR 0010, #141, #26). Nothing is published until the owner sets up nuget.org.
- Morse: the tabs are documents. Open several canvases, searches, reports, EQL consoles and type editors at once from New tab, close them with the × or a middle click, move them left or right from the tab's menu. The open tabs of each connection, with the view file of each canvas, each search pattern and the tab in front, come back after a restart (#121; dragging tabs and collapsing side panes are #171).
- Morse: a Log pane under every screen keeps each status line the client showed, with an errors-only filter, an error count, Copy and Clear (#120). A Settings dialog sets the default namespace, theme, font size and history size, and is kept in `settings.json`; RobinSPARQL reads the same file.
- RobinSPARQL: Comment and Uncomment buttons (and Ctrl+/ or Cmd+/) for the selected lines, and a completion popup: typing `?`, `$` or `<` offers the variables and IRIs already in the query, and Ctrl+Space offers keywords and prefixes, adding the `PREFIX` line for a well-known one (#124).
- RobinSPARQL: CONSTRUCT and DESCRIBE queries now work and show as a graph. Result tabs show the grid, text, CSV or HTML for a table, and Turtle, RDF/XML, RDF/JSON, N-Triples or HTML for a graph, and Export saves the view that is showing to a file (#123).
- ADR 0007: the suite stays one repository, Ariadne ships as a NuGet package from it, with the criteria for splitting later and a clean new repository for the public launch (#139).
- Ariadne is a NuGet package, `AbRdfSuite.Ariadne`, targeting `net10.0` and `net11.0`, with a package readme, Source Link, symbol package (`snupkg`) and package validation. Projects are not packable unless they opt in; AppCore, the clients and the tests stay unpackaged. `Microsoft.Extensions.Logging.Abstractions` is now an explicit dependency (ADR 0008, #140).
- RobinSPARQL: several editors in tabs, each with its own text, syntax, connection and result, and a Connections list with New editor (or double-click a connection). Open tabs and their text come back at the next start (#122).
- Morse: right-click the empty background of the Canvas to lay the graph out automatically (#156).
- Morse: the Search tab is a pattern you draw. Drag entity types from the palette onto it as boxes, join them with arrows (directional, non-directional, elastic), set conditions in the form below, and run it as a network search; the form stays as another view of the same pattern (#154, replaces the form-only search of #116).
- Morse: drag an entity type from the palette onto the canvas to add an entity where it is dropped (#150).
- `docs/running.md`: how to run Morse and RobinSPARQL from source or from a published zip, on Windows first.
- Demo mode: `samples/demo.nq` (a small company network) with a saved canvas view, a Demo button in Morse that opens them with no server, step-by-step instructions in `docs/demo.md`, and a test that every tab works on the committed sample (#147).
- Morse: export the canvas as a PNG or SVG picture, and the statements about its entities as N-Triples or CSV (#118). The animated GIF export and print of the legacy client are dropped on purpose.
- Morse: a Search tab to build network searches in a form (entities, conditions, directional, non-directional and elastic links), see the EQL it makes, pick a network from the results, and add networks to the canvas (#116). Morse: a Reports tab for what the selected entity owns and who owns it, drawn as a graph and addable to the canvas (#117).
- Morse: save, open and recent views (a JSON file of the entities on the canvas and where they sit; links are read from the store when it opens) (#115). Morse: a local file as the store, with no server (#119). Backed by `ViewFile`, `RecentFiles` and a file form of `ConnectionProfile` in `AppCore`.
- Morse Canvas tab: a palette of entity types with colours and optional pictures, entities as draggable boxes, links drawn in link mode, dialogs to add and edit entities and choose a link type, expand, delete, layout and a properties panel (#112, #113, #114). Backed by `EntityCanvasViewModel`, `EntityFormViewModel` and `TypeImageStore` in `AppCore`. Replaces the empty Network placeholder tab.
- Morse graph view for network search results: boxes and labelled arrows laid out with MSAGL, select, expand a node, show all, and switch link types on and off (#42). Backed by `GraphExplorer` in `AppCore`.
- Morse Types tab: list, create, change and delete entity types (with attributes and a parent) and link types (direction, from and to) through the Ariadne DDL services (#41). Backed by `SchemaEditor` and `SchemaEditorViewModel` in `AppCore`.
- `editors/vscode-eql`: a TextMate grammar and minimal VS Code extension for `.eql` files, with a sample of every valid golden statement (#35).

- Tests that run every golden EQL statement through the whole path and parse each generated SPARQL query and update with dotNetRDF, in memory and on Fuseki and Oxigraph (#32).

- `docs/testing.md`: test fixtures, what covers what, and how the legacy `AriadneUnitTests` map onto the new tests (#21, #22, #23).

- `docs/connecting-stores.md`: how to connect Fuseki, Oxigraph, GraphDB and Virtuoso over the SPARQL Protocol, linked from the README (#61).
- Live test: wildcard network search on Fuseki and Oxigraph, showing no reasoner is needed (#62).

- The client live tests in `AppCore.Tests` use the same Fuseki and Oxigraph containers, so no live test is skipped in the Linux CI job (#104). Their closed-port check now uses `127.0.0.1` instead of a LAN address.

- Live store tests start Fuseki and Oxigraph in Docker with Testcontainers when Docker is available, so `dotnet test` needs only Docker; CI runs them on the Linux runner against both stores. Environment variables still take precedence (#20, #25).

- `docs/api-outline.md`: outline of the public API of `AbRdfSuite.Ariadne` (#15).
- Logging test showing the connector logs through `Microsoft.Extensions.Logging` (#18).

- Morse EQL tab: script editor with EQL highlighting, Run, Check syntax, Cancel, a result per statement (table, message or description), the SPARQL generated for each statement, and a problems list with line and column (#40). Backed by `EqlConsole` and `EqlConsoleViewModel` in `AppCore`.
- `docker/docker-compose.yml`: Fuseki 6.4 (TDB2, persistent) and Oxigraph 0.5 with a seed script and test dataset; deployed on a home server. See `docs/backend.md`.
- Live tests (skipped unless `ABRDF_LIVE_FUSEKI` or `ABRDF_LIVE_OXIGRAPH` is set) for the connector, the Ariadne EQL path and the client logic, passing on both stores.
- `AbRdfSuite.Morse`: Avalonia shell with a connection manager (create, edit, delete, test, connect) and placeholder tabs for the EQL, type and network views (#39).
- Credentials without plaintext secrets: `ICredentialStore` with environment-variable, in-memory and chained stores, and HTTP Basic authentication from them; see `docs/credentials.md` (#19, partly).
- `ConnectionProfile` gained `Username` and `AriadneNamespace`.
- RobinSPARQL on Avalonia: saved connections (JSON workspace file, no secrets), editor syntax choice, Cancel, query history and Copy as CSV (#95).
- `docs/manual_testing.md`: checks that need a real store or display.
- ADR 0006: Avalonia is the client technology (#37).
- `AbRdfSuite.AppCore`: UI-free connection profiles, `QueryWorkbench`, `WorkbenchViewModel` and `GraphLayout` (Microsoft.Msagl, MIT).
- `AbRdfSuite.RobinSparql`: spike of RobinSPARQL on Avalonia with AvaloniaEdit and the legacy `.xshd` highlighting, a results grid and headless UI tests (#38).
- Dependabot configuration for NuGet and GitHub Actions, weekly (#71).
- `THIRD_PARTY_NOTICES.md`, generated by `scripts/generate-third-party-notices.sh` and checked in CI (#57).
- CI job `licence-check`: `nuget-license` fails on any package outside the OSI allowlist in `licenses/allowed-licenses.json`, with reviewed overrides in `licenses/overrides.json` (#56).
- `EqlParser`, `EqlTranslator` and `EqlSyntaxException`: a hand-written EQL parser that reproduces the legacy parser's XML for all 46 golden cases, with line and column in errors and a few deliberate fixes (decimal literals, chained queries, link lists). `AriadneSession` runs EQL with it. See ADR 0005 and `docs/eql-grammar.md` (#28, #29, #30, #31, #34, #88).
- `AriadneOperator.NotEquality`, for `NOT =` in searches.
- `NetworkSearchService`: network search over `IStoreConnector` (fixed and elastic links, non-directional links, attribute conditions), replacing the legacy `NetworkSearchEngine`, `SeElasticProcessor`, `SeNonDirectionalProcessor` and the generated lexer. Network search XML (EQL form and the older `MorseEntity` form) runs through `AriadneXmlExecutor` (#78). See ADR 0004 for the differences from the legacy engine.
- `AriadneXmlExecutor`, `AriadneSession`, `IEqlTranslator` and `EqlStatements`: run the legacy Ariadne XML (DDL, DML, describe, tabular search) and EQL scripts, with transactions held per session instead of in statics (#73). See ADR 0004.
- `LocalStoreConnector`: an `IStoreConnector` over an in-process quad store, optionally persisted to an N-Quads file, for offline use, demos and tests. It replaces the legacy `CsvFileDbConnector`, which despite its name held N-Triples (#80).
- `StoreTransaction`: buffered transactions over the SPARQL Protocol (commit sends the updates as one request, rollback discards them), and `ReportService` with owned and owner reports that terminate on cycles; semantics documented in `docs/ddl-port-notes.md` (#79).
- `TabularSearchService`: builds and runs tabular searches (one row per entity) from a `SimpleSearchQuery`, with typed comparisons, escaped values and results as `QueryResult`; snapshot and behaviour tests included (#77). Differences from the legacy engine are in `docs/ddl-port-notes.md`.
- `DescribeService` and `DescribeXml`: read entity types, link types and attribute types back as model objects and render them in the legacy XML shapes, with snapshot tests (#76).
- `DmlService`: async DML for entities, attribute values and links over `IStoreConnector`, with domain and range checks, duplicate-link detection (including symmetric link types) and tests that run every generated update through a real SPARQL 1.1 engine. Differences from the legacy engine are in `docs/ddl-port-notes.md` (#75).
- `DdlService`: async DDL for entity types, link types and attribute types over `IStoreConnector` (create, delete, rename, alter, bind and unbind), with tests that run every generated update through a real SPARQL 1.1 engine. Behaviour changes from the legacy engine are listed in `docs/ddl-port-notes.md` (#74).
- Ariadne model classes (`AriadneEntity`, `AriadneEntityType`, `AriadneAttributeType`, `AriadneLink`, `AriadneLinkType`, `AriadneEntityAttribute`, search query and filter types, `SemanticUri`, `AriadneOperator`) and exception types (`AriadneGeneralException` and five subclasses) in `AbRdfSuite.Ariadne`, with nullable annotations, argument validation, message text and unit tests (#72). The legacy `triple` class is covered by `Sparql.Triple`; `AriadneSearchLink` moves with the network search port (#78).
- Async SPARQL-over-HTTP connector layer on dotNetRDF, and SPARQL 1.1 term and Update builders with IRI helpers (#73).
- Golden files for the legacy EQL parser: 46 inputs and the exact XML or error each produces, with a `GoldenRunner` to regenerate and verify them, in `tests/golden/` (#11).
- ADR 0002 recording the canonical source tree decision and what was dropped (#4).
- Morse: drag a rectangle on the empty canvas to mark the boxes it touches, then drag any marked box to move them all together; clicking elsewhere clears the marks (part of #39).
- Morse: Open view reads the XML views saved by the first Morse (`MorseView` with `ViewElement`s). Each entity is placed where its box was; entities no longer in the store are counted in the status line, and Save view asks for a new JSON file instead of overwriting the old one (#41).
- Morse: the Canvas has Types and Properties buttons that hide or show the entity types pane and the properties pane, giving the canvas the room; a pane comes back at the width it had (part of #55); a hidden pane stays hidden the next time Canvas opens (#55).
- Morse: the Search tab has a Table button. With one entity box of a named type and its conditions, Search shows a grid of the matching entities and the `SELECT * FROM …` EQL it ran, and Add to canvas puts the selected rows on the canvas (#51).
- Morse: Ctrl (Cmd on macOS) with the mouse wheel zooms the Canvas from 25% to 400%, the 100% button resets it, and dragging with the middle button pans; the headless tests now cover dragging in Link mode, which completes #39.
- Morse: drag a tab's header onto another tab to move it there; the order is remembered with the open tabs (part of #55).
- Morse: entity type pictures are kept in the store (a `foaf:depiction` statement holding a `data:` URI, up to 192 KB) as well as in the local cache, so a picture set on one computer shows on any other that connects to the same store. Opening the Canvas fetches the store's pictures, and sends local pictures the store lacks, which migrates existing ones; clearing a picture clears it in the store (#40).
- Morse: drag a tab's header well clear of the tab strip, or choose Open in new window from its menu, to give it a window of its own; closing that window puts the tab back at the end of the strip (#55). A tab in its own window is not kept in the saved layout until it is put back.
- Morse: Layout on the Canvas moves the boxes (and the links with them) to their new places over about 0.4 seconds instead of jumping; pressing on the canvas stops the move where it is (#118).
- Importing a Turtle, N-Quads or JSON-LD document that holds an RDF-star quoted triple now fails before anything is written, with a message that names ADR 0012; before, earlier batches could already be in the store. The ADR records the RDF 1.2 go/no-go and what the pinned dotNetRdf can and cannot read (#18).
- Licence: the project is released under the MIT licence (`LICENSE`); the NuGet package carries the `MIT` licence expression, the VS Code extension ships the licence file, and the release check now fails a package without it (#56).
- Releases: tagging a version now also builds self-contained Morse and RobinSPARQL downloads for Windows, Linux and macOS (Apple silicon and Intel) and attaches them, with checksums, to the GitHub Release (#14, #7).
- Change fragments: each pull request adds one file under `changes/` (and, for UI, filesystem or external API changes, one under `changes/manual/`) instead of editing `CHANGELOG.md` and `docs/manual_testing.md`, so parallel pull requests no longer conflict. `scripts/assemble-changes.py` folds them in at release time, and a CI job requires a fragment or `No changelog: <reason>` in the PR description (#121).
- `scripts/new-worktree.sh` creates a git worktree from one shared, pre-built clone with a shared NuGet cache, so a new piece of parallel work starts in about a second instead of after a fresh clone and restore; see `docs/dev-worktrees.md` (#123).
- Ariadne: SHACL shapes are generated from the entity types and their attribute datatypes (`ShaclService`), data can be checked against them with readable messages, and `RdfTransfer.ValidateAgainstSchema` makes an import refuse non-conforming data (opt-in, off by default) (#17).
- Ask in English: the EQL tab of Morse has a panel where a question is turned into EQL by a model of your choice (a command such as `ollama run`, or a server with a chat-completions API), shown and syntax-checked, and run only on **Run draft**; a draft that changes data needs a second, explicit confirmation. Ariadne gains `EqlPrompt` (schema, grammar and examples as a prompt, shared with the MCP server), `IQueryDrafter` and two drafters (#19).
- Passwords typed into Morse or RobinSPARQL are now kept by the operating system (macOS Keychain, Linux Secret Service through `secret-tool`, Windows DPAPI) and survive a restart; the environment variable still wins and memory is the fallback (#33).
- MCP server (`src/AbRdfSuite.Mcp`, `abrdf-mcp`): an AI client over stdio can list the schema (`describe_schema`) and run EQL (`run_eql`, with a dry run) and bounded SPARQL (`run_sparql`) against any SPARQL 1.1 store or an N-Quads file (#42).
- MCP guardrails for model-written queries: read-only (writes and SPARQL updates, `CONSTRUCT`, `DESCRIBE` and `SERVICE` are refused), row, time, size and statement limits, EQL and SPARQL parsed first with positioned errors a model can fix, and results labelled as untrusted data (#43).
- MCP server: the schema summary, the EQL grammar and 26 worked examples (checked by a test against the demo data) are offered as resources, and a `write_eql` prompt puts them together to teach a model EQL (#44).
- Staged change sets with approval: Ariadne stages EQL edits as a reviewable change set (EQL plus the generated SPARQL Update) without touching the store, and applies it as one request only when a person approves; the MCP server offers `propose_change` and `list_changes` with `--changes <folder>`, and `abrdf-mcp changes list|show|approve|reject` decides (#45).
- Changes tab in Morse: change sets proposed by an AI client (the `--changes` folder of `abrdf-mcp`) are listed with what each would add, change or remove drawn as a graph (signs and colours, with the old and new values listed), and a person approves, which applies the whole set as one request, or rejects with a reason; every decision is in the activity log, and the folder can be set in Settings (#46).
- Evaluation harness (`eval/AbRdfSuite.Eval`, `abrdf-eval`): 58 questions about the demo dataset, each with reference EQL, reference SPARQL and a checked answer; any model with a command line is scored on EQL (with the prompt the client's assistant sends) and on raw SPARQL by whether its query returns the reference rows (extra columns are fine), and the run is written out with model, date and a hash of the prompts. The first published run (a local 9.5 GB model: 93% correct with EQL, none with raw SPARQL) is in `docs/eval.md` and `docs/eval-results` (#47).
- VS Code extension for EQL: a grammar snapshot test, `.vsix` packaging in CI on every change, and a tag-driven publish workflow for the Marketplace and Open VSX that waits only for the publisher accounts and tokens (#49).
- Morse: the Types tab shows a live preview of the entity type being edited (its colour, name and attributes) beside the form, and hides it in narrow windows (#133).
- Client downloads install like normal apps: macOS builds are a double-clickable `.app` bundle (`Morse.app`, `RobinSPARQL.app`) with an icon, Linux archives include a `.desktop` launcher and `install.sh`, Windows archives include `install.ps1` for a Start menu shortcut, and both apps now have an icon (embedded in the Windows executable and set as the window icon) (#173).
- Release builds now include a Windows setup `.exe` (per-user, with an uninstaller), a Linux AppImage and a macOS `.dmg` for Morse and RobinSPARQL, next to the existing archives (#180).
- MCP server: `--http <port>` serves the Streamable HTTP transport. It binds to loopback by default, needs a bearer token for any other address, and offers `propose_change` over HTTP only with `--http-allow-changes` (#191).

### Changed

- The new solution now targets net11.0 with the .NET 11 SDK (ADR 0003).
- AriadneEngine.csproj now references the committed dlls/NLog.dll via a HintPath, so MasterProject.sln builds again (#10).
- Replaced internal hostnames, TFS server names, AD usernames and a machine name in config, test sources, solution files and docs with placeholders such as `localhost` and `example.org`; `DefaultConnections.morse` is now a single sample connection (#3).
- CI: the macOS build and test run nightly, on version tags and on demand instead of on every pull request, so its slow runner no longer queues in front of merges (#122).
- Morse: form pages share one "form column" style: fields stop at 600 px and sit at the left of the page instead of stretching across a wide window; it is used on the Types forms and the connection screen (#134).
- Morse: on the Types page the From types and To types of a link type are drop-downs with a tick box for each entity type in the store, instead of free text; a type named by the link type that no longer exists is listed as such so it can be unticked (#136).
- Morse: the window has a fixed size (1000 by 640, no resizing or maximising) while it shows the connection screen; once connected it resizes as before, and Disconnect brings the fixed size back (#142).
- Morse: on the Search tab the pattern canvas gets about four fifths of the height and the form view of the pattern the rest (the splitter still moves it), and the hint on an empty canvas is centred in the visible area (#144).
- EQL and SPARQL keywords are now blue instead of red, so they no longer look like errors; strings are brown (#153).
- The Docker test stores (Fuseki, Oxigraph) now listen on `127.0.0.1` by default; set `BIND_ADDRESS=0.0.0.0` to expose them on a trusted network (#205).
- Importing an RDF file warns when the parser stores an IRI in another form than the file wrote it (a bare host gains a slash, non-ASCII letters are escaped); the behaviour is documented in `docs/api-outline.md` (#215).
- Morse asks before it deletes an entity or a link from the canvas (button, Delete or Backspace key, context menu), because the delete cannot be undone (#238).

### Removed

- `AriadneInfo` placeholder and its smoke test, superseded by the real library and its tests.
- Ariadne: the legacy XML layer is gone before the first release. `EqlXmlWriter`, `EqlParser.Parse`, `IEqlTranslator`, `AriadneXmlExecutor`, `AriadneSession.ExecuteXmlAsync` and the XML form of network search are removed; EQL runs from the syntax tree only, and `AriadneSession` takes an `IEqlCompiler` such as `EqlTranslator`. Answers are still the `Results` XML. The comparison with the XML path is replaced by golden SPARQL files (#54, [ADR 0009](docs/adr/0009-eql-direct-compilation.md)).
