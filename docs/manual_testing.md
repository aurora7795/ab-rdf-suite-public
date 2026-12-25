# Manual testing

Checks that automated tests cannot cover: a real triple store and a real display. Run them before a release and after
changes to a client. Automated coverage is described in each section so you can skip what a test already proves.

## RobinSPARQL (Avalonia)

Needs a SPARQL 1.1 endpoint. Start the project's stores (see [backend](backend.md)):

```bash
docker compose -f docker/docker-compose.yml up -d
docker/seed.sh http://localhost:3030 http://localhost:7879
```

Fuseki is then at `http://localhost:3030/ds/sparql` and Oxigraph at `http://localhost:7879/query`. The dataset has 21
triples, so `SELECT * WHERE { ?s ?p ?o }` returns 21 rows.

Run the client from the repository root:

```bash
dotnet run --project src/AbRdfSuite.RobinSparql
```

| Step | Expected result |
| --- | --- |
| Start the app with no saved settings | One connection, "Local Fuseki", with the query endpoint `http://localhost:3030/ds/sparql`, and a starter query in the editor with highlighting |
| Choose `SparqlUpdate11` in Syntax, enter `INSERT DATA { <urn:a> <urn:p> "one" }`, press Run | Status shows "Update completed." |
| Choose `SparqlQuery11`, enter `SELECT * WHERE { ?s ?p ?o }`, press Run | A grid with columns `s`, `p`, `o` and one row, and a status such as "1 row(s). (12 ms)" |
| Press "Copy as CSV", paste into a text editor | Header row plus one line per row, commas and quotes escaped |
| Stop Fuseki and press Run | Status starts with "Error:", no crash and no dialog |
| Run a slow query and press Cancel | Status shows "Error: Cancelled." and Run is enabled again |
| Enter a name, change the endpoint, press "Save as", restart the app | The connection is in the list with the endpoint you saved |
| Delete a saved connection | It leaves the list. The last remaining connection cannot be deleted |
| Run two different queries, pick the first from History | It is loaded into the editor. Running a query again moves it to the top |
| Switch the operating system between light and dark | The window follows. Highlighting colours stay readable (known gap, see #95) |

Saved connections and history are in `workspace.json` under the user's application data folder (`AbRdfSuite`). The file
holds no passwords. Delete it to start fresh.

Live checks of what these windows do against real Fuseki and Oxigraph are automated (see [backend](backend.md)); the
remaining manual part is looking at the real window. Automated: `AbRdfSuite.RobinSparql.Tests` drives the real window headlessly (run, error display, highlighting, syntax
choice, saving and restoring connections, Cancel and Copy button state). `AbRdfSuite.AppCore.Tests` covers the store,
history, cancel and export. Not covered: a live endpoint, the clipboard and real rendering.

## Morse (Avalonia)

Run it from the repository root:

```bash
dotnet run --project src/AbRdfSuite.Morse
```

| Step | Expected result |
| --- | --- |
| Start the app | Connection manager with "Local Fuseki" selected and its fields filled in |
| With Fuseki stopped, press Test | Status starts with "Failed:" and the app stays responsive |
| Start Fuseki and press Test | Status "OK: Connected to localhost." |
| Press New, fill in a name and endpoint, press Save | The connection appears in the list. Restart the app and it is still there |
| Enter a user name and a password, press Save | The password box empties. Open `workspace.json` and confirm the password is not in it |
| Set `ABRDF_SECRET_MORSE_<NAME>` and restart | Connect to a store that needs Basic authentication works without typing the password |
| Type `nope` as the query endpoint and press Save | Status explains that the endpoint must be an http or https URL |
| Press Connect | The tabs appear (Overview shows the connection; EQL, Types and Network are placeholders). Disconnect returns to the manager |
| Delete the selected connection | It leaves the list. The last connection cannot be deleted |

### Morse: import and export RDF (#76) — pending

Connect to a scratch store with an Ariadne namespace first.

| Step | Expected result |
| --- | --- |
| Open the connection screen before connecting | Import RDF… is disabled |
| Connect, leave the graph box blank and press Import RDF… with a `.ttl`, then a `.nq`, then a `.jsonld` file | Each status says "Imported N triples from name…"; the Canvas finds the entities |
| Type a graph IRI in the graph box and import | The status ends "into <graph>." and the triples are in that graph |
| Import a file with a syntax error | The status says "Error: Could not read …  Nothing was imported."; the store is unchanged |
| On the Types tab select an entity type; Export type data… and save as `person.ttl` (then `.nq`, `.jsonld`) | The button is disabled until a type is selected; the status says "Exported Person to person.ttl."; the file holds only that type's entities, attributes and links |

### Morse: EQL tab

Connect to a store first (see above). Use a connection with an Ariadne namespace, for example `http://example.org/ont#`,
so that bare type names such as `Person` resolve.

| Step | Expected result |
| --- | --- |
| Open the EQL tab | An editor with `LIST ALL_ENTITY_TYPES;` and keywords in colour |
| Replace the text with the script below and press Run | One result per statement in the list on the left. Status "6 statement(s) run." |
| Select `SELECT name, age FROM Person WHERE age > 18;` | A grid with columns `name` and `age` and one row, `Ann`, `40` |
| Select `CREATE ENTITY_TYPE ...` | The message "Person added" |
| Open the Generated SPARQL tab | The SPARQL sent for the selected statement (an `INSERT` for a create, a `SELECT` for a search) |
| Select `DESCRIBE ENTITY_TYPE Person;` | The description of the type as indented XML |
| Add a typo (`name BLOB`) and press Check syntax | The Problems tab shows the line and column. Selecting the problem puts the caret there. Nothing ran |
| Press Run on a script with an error in statement 3 | Statements 1 and 2 ran, the list stops at the error, and the status says so |
| Run `BEGIN TRANSACTION IN http://example.org/g;` and a `CREATE ENTITY`, then `END TRANSACTION;` in a second run | Nothing is written until the end statement (check Generated SPARQL: one `INSERT` at the end) |

```text
CREATE ENTITY_TYPE Person (name STRING, age INTEGER);
CREATE ENTITY Person (name 'Ann', age 40);
CREATE ENTITY Person (name 'Bob', age 12);
SELECT name, age FROM Person WHERE age > 18;
DESCRIBE ENTITY_TYPE Person;
LIST ALL_ENTITY_TYPES;
```

### EQL: update and delete by search (#31) — pending

| Step | Expected result |
| --- | --- |
| Against Fuseki, then Oxigraph, create a few `Person` entities and run `UPDATE ENTITY Person SET (age 50) WHERE name = 'Ann';` | "1 entity updated"; `SELECT name, age FROM Person;` shows the new age for Ann only |
| Run `DELETE ENTITY Person WHERE age > 30;` | "N entities deleted"; the entities and their links are gone, other types are untouched |
| Run `DELETE ENTITY Person;` | Refused: "needs a Where clause"; nothing is deleted |

### Morse: canvas

Needs a connection with an Ariadne namespace such as `http://example.org/ont#`, and at least two entity types and one
link type (create them in the Types tab).

| Step | Expected result |
| --- | --- |
| Open Canvas | The palette lists the entity types, each with a colour swatch |
| Drag `Person` from the palette onto the canvas | The same dialog opens, and the new entity is placed where you dropped it |
| Pick `Person` and press Add entity (or double-click it) | A dialog with one field per attribute and a label. A whole number field refuses text |
| Fill it in and press OK | A box with the label and type appears and is selected. The properties panel lists its values |
| Add a second entity, drag its box | It follows the mouse. Arrows follow it |
| Turn on Link mode, drag from one box to another | A dialog offers the link types that fit. After OK an arrow with the type name appears |
| Drag between a pair no link type fits | The status line says that no link type joins them |
| Click an arrow, press Delete | The link is removed from the store and the canvas |
| Select an entity, press Edit, change a value | The box and the properties panel update |
| Double-click a box, or right-click and choose Expand | Its neighbours are fetched and drawn |
| Clear canvas, then Expand again after adding the entity back | Entities are loaded from the store, not kept in the app |
| Layout | The boxes are arranged by MSAGL |
| Right-click the empty background of the canvas, choose Layout | The same automatic arrangement as the Layout button |
| Set image… with a PNG | The palette and every box of that type show the picture. The file is copied to the application data folder under `AbRdfSuite/type-images`. Remove image goes back to the swatch |

Delete on an entity removes its links from the store too. Several links between the same two entities are drawn on top
of each other.

### Morse: views and local file store

| Step | Expected result |
| --- | --- |
| In the connection manager press New file…, pick a name such as `scratch.nq` | The form fills in with the file path as the query endpoint. Set an Ariadne namespace, Save, Connect |
| Create a type in Types, add entities on the Canvas | Works with no server running. The file appears next to the name you chose and grows with each change |
| Disconnect, connect again | The types and entities are still there |
| Open file… on an existing `.nq` or `.nt` file | The data in it can be browsed. The file is rewritten as N-Quads after every change, so keep a copy of an `.nt` file you care about |
| Canvas: arrange some entities, Save view as… | A `.json` file is written. The name shows next to the buttons |
| Clear canvas, pick the view in Recent views | The entities come back in the same places, with the links between them |
| Delete one of the entities in the EQL tab, open the view again | The rest opens and the status says how many no longer exist |
| Open a file that is not a view | A message says so and the canvas is untouched |

### Morse: search by drawing, and reports

| Step | Expected result |
| --- | --- |
| Connect with an Ariadne namespace, open Search | An empty pattern canvas with a palette of entity types (and Any type) on its left, and the same pattern as a form below it |
| Drag `Person` from the palette onto the pattern | A box `a: Person` appears where you dropped it. Double-clicking a type in the palette also adds one |
| Drag `Company` onto the pattern, then drag the boxes around | Boxes follow the mouse |
| Switch on Link mode and drag from `a` to `b` | An arrow `any link` joins them. Click an arrow or a box to select it (blue); Delete selected, or the Delete key, removes it |
| In the form below, press + Condition under `a`, fill in attribute `role`, comparison `=` and value `Engineer` | The box shows `role = Engineer` as you type |
| In the form, change the link's type to `worksFor`; choose Non-directional or Elastic (hops) | The arrow caption changes. Elastic arrows are dashed, non-directional ones have two heads |
| Press Search | The status says how many networks were found, the EQL box shows the same pattern as a `SELECT NETWORK` statement, and the graph on the right draws the networks |
| Pick one network in the chooser above the graph | Only that network is drawn. Clear the choice to see them all together |
| Add to canvas | The entities of the chosen network (or all of them) and their links appear on the Canvas tab |
| Draw an arrow, remove one of its boxes, or leave a condition with no attribute name, then Search | A message explains what is wrong and nothing runs |
| Open Reports with nothing selected | The buttons are disabled and a line says to click an entity on the Canvas tab |
| Select an entity on the Canvas tab, open Reports, press What it owns | The entities it owns directly or through others are listed with their types, and drawn as a graph |
| Select another entity on the Canvas tab and return to Reports | The last report is re-run for the new entity |
| Press What it owns on an entity that owns nothing (a City in the demo) | The status says nothing was found |
| Press Who owns it | The entity itself comes first, then everything that owns it |
| Add to canvas | The listed entities appear on the canvas |

### Morse: demo with no server

Follow [demo.md](demo.md) from the top on a computer with no store running; [running.md](running.md) says how to start the program.

| Step | Expected result |
| --- | --- |
| Press Demo, Save, Connect | The status says Connected to Demo. No server is needed |
| Canvas → Recent views → `demo.morseview.json` | 15 entities and 21 links appear, laid out |
| Search for Engineers who work for a Company | Two networks, with the EQL shown |
| Reports → What it owns on Nova Energy | Smart grid and Vision model are listed and drawn |
| Edit an entity, close Morse, start it again and connect to Demo | The change is still there. Press Demo again: it does not overwrite your copy |

### Morse: exports

| Step | Expected result |
| --- | --- |
| Put a few linked entities on the canvas, Export ▾ → Picture (PNG)… | A PNG of the canvas opens in an image viewer and shows the same boxes and lines |
| Export ▾ → Picture (SVG)… | The SVG opens in a browser, with a box per entity and the link names on the lines |
| Export ▾ → Statements, save as `.nt` | Every statement about the entities on the canvas, one per line. Loading the file into a store gives the same statements |
| Export ▾ → Statements, save as `.csv` | A spreadsheet opens it with columns subject, predicate, object, kind, datatype and language |
| Choose a folder you cannot write to | The status line shows an error and nothing crashes |

### Morse: network graph

In the EQL tab, create two entity types, a link type and a few entities and links (see the EQL steps above), then run a
network search with the link namespace as the `IN` URL, for example
`SELECT NETWORK IN http://example.org/ont# FROM Person p, Company c WHERE * LINKFROM DIRECTIONAL_LINK p TO c = worksfor;`.

| Step | Expected result |
| --- | --- |
| Select the network search in the result list | A Graph tab appears next to Results |
| Open Graph | Boxes for the entities, arrows labelled with the link type, "N of N entities" |
| Click a box | A blue outline marks it |
| Untick a link type on the left | Its arrows disappear |
| With more than 40 entities in the result | Only the best-connected one is shown. Select a box and press Expand selected (or double-click it) to reveal neighbours. Show all and Reset work as named |

### Morse: Types tab

Needs a connection with an Ariadne namespace such as `http://example.org/ont#`. Without one the tab says so.

| Step | Expected result |
| --- | --- |
| Connect and open Types | The lists fill in. Status "N entity type(s), M link type(s)." |
| Entity types: New entity type, name `Person`, Add attribute `name` (string), Save | Status "Saved Person." and it appears in the list, selected |
| Add attribute `age` with data type integer, Save | The type now has both attributes |
| Rename the attribute `age` to `years` and change its type, Save | Works while no entity has a value for it. Otherwise the status explains why not |
| Remove an attribute row, Save | The attribute leaves the type |
| Change the name to `Human`, Save | The type is renamed |
| New entity type `Employee` with parent `Person` | Created as a subclass. The parent can only be set when creating |
| Link types: New link type `worksFor`, from `Person`, to `Company`, Directional ticked, Save | Created and selected. Editing changes direction, name, from and to |
| Delete type | It leaves the list. A type name such as `1st` or `my_type` is refused with a message |
| Open EQL and run `DESCRIBE ENTITY_TYPE Person;` | Shows what the Types tab created |

Not supported yet, and reported as such: `UPDATE LINK`, parameters (#86).

Automated: `AbRdfSuite.Morse.Tests` drives the real window headlessly, and `AbRdfSuite.AppCore.Tests` covers validation,
credentials (including that no password reaches the workspace file) and connection tests against a stubbed endpoint.
Not covered: a live endpoint, a real Oxigraph, and Basic authentication against a real server.

### Morse: light and dark theme

| Step | Expected result |
| --- | --- |
| Set the system to dark mode, start Morse, open the Demo | Entity box labels are light on the dark fill, with the type name dimmer below. Link labels, the graph boxes in Search and Reports, and the EQL keywords are all readable |
| Switch the system to light mode | The same screens, with dark text on light fills |
| In EQL type `LIST ALL_ENTITY_TYPES;` | The keyword is coloured in both themes and stays readable on the editor background |

### Morse: log pane and settings

| Step | Expected result |
| --- | --- |
| Press Test or Connect on a connection that cannot be reached | The Log pane opens by itself, the header shows `1 error`, and the line is red-flagged `ERROR` with the source in brackets |
| Tick Errors only | Only the errors remain |
| Select some lines and press Copy, then paste into a text editor | The selected lines are pasted; with nothing selected, all shown lines are |
| Press Clear | The log and the error count empty |
| Press Settings, change Theme to Dark and Font size to 18, press Save | The window changes theme and text size at once, and the same after restarting Morse |
| Settings: set a default namespace, connect to a file or server whose connection has none | The Canvas, Search, Reports and Types tabs are available |
| Settings: set History size to 3, open and save four different views | Only the three newest are in Recent views |

### RobinSPARQL: several editors in tabs (#122)

| Step | Expected result |
| --- | --- |
| Start RobinSPARQL. On the left is a Connections list, above the editor a tab strip with one tab, "Query 1 · Local Fuseki" | One tab, its connection named on the header |
| Fill the fields and press Save as to add a second connection (for example Oxigraph `http://oxigraph.example:7879/query`) | It appears in the Connections list |
| Select Oxigraph in the list and press New editor (or double-click it) | A tab "Query 2 · Oxigraph" opens in front with the default query. "This tab uses" shows Oxigraph |
| Run in Query 2, switch to Query 1 and run there against Fuseki (`http://fuseki.example:3030/ds/sparql`) | Each tab shows its own result and status; switching tabs switches the text, syntax, connection and grid. A run in one tab keeps going while you look at another |
| Type in one tab, press Ctrl+Z, switch tabs and back | Undo applies per tab |
| Change a tab's syntax to Turtle | Only that tab changes |
| Press the × on a tab | The tab closes; the last tab cannot be closed |
| Close the window and start it again | The same tabs, text, syntax and connections are back, with the same tab in front. Results are not kept |
| Light and dark theme (system setting) | Tab headers, connection list and editor text follow the theme |

Automated: `EditorTabsTests` (AppCore) and the two tab tests in `AbRdfSuite.RobinSparql.Tests`.

## NuGet package: first real publish

Run once, after the owner has reserved the package ID on nuget.org and configured trusted publishing (see [releasing](releasing.md)). The dry run on pull requests proves everything except the push.

| Step | Expected result |
| --- | --- |
| Push a prerelease tag such as `v0.1.0-preview.1` on `main` and approve the `nuget` environment | The Release workflow's publish job succeeds and a GitHub Release with the `.nupkg` and `.snupkg` appears, marked as a prerelease |
| Wait for nuget.org to index the package, then in an empty folder run `dotnet new console`, `dotnet add package AbRdfSuite.Ariadne --prerelease` and build | The package restores, the build succeeds on `net10.0` and on `net11.0`, and the package page shows the readme, the licence and the repository link |
| In an IDE, step into an Ariadne method from the console project | Source Link downloads the source from the tagged commit |

### Morse: tabs as documents (#121)

| Step | Expected result |
| --- | --- |
| Connect with a namespace | Overview, Canvas, Search, Reports, EQL and Types tabs, each with a × |
| New tab, Canvas | A second tab "Canvas 2" opens in front with its own empty canvas |
| New tab, Search, then draw a pattern | A tab "Search 2"; its pattern is independent of "Search". Add to canvas puts the result on the canvas you were last looking at |
| New tab, Reports while "Canvas 2" is in front | The report follows the selection on "Canvas 2" |
| Open a saved view in each canvas | Each canvas shows its own view |
| Right-click a tab, Move left or Move right | The tab moves one place |
| Press × on a tab, or middle-click it | The tab closes; the tab beside it comes to the front |
| Close Morse and start it again, connect to the same connection | The same tabs come back in the same order, each canvas reopens its view file, each search pattern is drawn again, and the tab you left in front is in front |
| Disconnect, then connect to a different connection | That connection has its own tabs (the standard six the first time) |

### RobinSPARQL: result views and export (#123)

| Step | Expected result |
| --- | --- |
| Connect to Fuseki `http://fuseki.example:3030/ds/sparql` and run `CONSTRUCT { ?s ?p ?o } WHERE { ?s ?p ?o } LIMIT 20` | Status "N triple(s). (X ms)". Tabs Grid, Turtle, RDF/XML, RDF/JSON, N-Triples and HTML appear above the results; the grid has subject, predicate and object columns |
| Click Turtle, RDF/XML and RDF/JSON in turn | The text of the graph in that syntax, coloured, and readable in light and dark themes |
| Click HTML | An HTML table of the triples (markup, not rendered) |
| With RDF/XML showing press Export… | A save dialog suggests `result.rdf`; the saved file holds the RDF/XML |
| Repeat on Oxigraph `http://oxigraph.example:7879/query` | The same views |
| Run `DESCRIBE <http://example.org/ada>` | A graph result with the same tabs |
| Run a SELECT | Tabs Grid, Text, CSV and HTML. Export saves the one showing (CSV, TSV or HTML) |
| Run an ASK | The Text tab shows true or false |
| Run a query that fails | No tabs, Export is disabled and the status shows the error |
| Run a second query after choosing the CSV tab | The CSV tab stays chosen when the new result has it |

### RobinSPARQL: SPARQL Results XML and JSON (#53) — pending

| Step | Expected result |
| --- | --- |
| Run `SELECT * WHERE { ?s ?p ?o } LIMIT 5` against Fuseki, then Oxigraph | Tabs Grid, Text, CSV, HTML, SPARQL XML and SPARQL JSON |
| Click SPARQL XML | A `<sparql>` document with `<uri>`, `<literal>` (with `datatype` or `xml:lang` where the data has them) and `<bnode>` bindings, coloured as XML |
| Click SPARQL JSON | A document with `head.vars` and `results.bindings`, each value with `type`, `value`, and `datatype` or `xml:lang` where present |
| With SPARQL XML showing press Export… | A save dialog suggests `result.srx`; the file holds the XML. SPARQL JSON suggests `result.srj` |
| Run `ASK { ?s ?p ?o }` | Tabs Text, SPARQL XML and SPARQL JSON; the XML holds `<boolean>true</boolean>` |

### RobinSPARQL: sign in to a connection (#34) — pending

| Step | Expected result |
| --- | --- |
| Start a Fuseki or Oxigraph behind HTTP Basic authentication (for example through a reverse proxy). In RobinSPARQL enter the query endpoint, a name, a user name and the password, press Save as | Status "Saved connection …". The password box is empty again and the user name stays |
| Run `SELECT * WHERE { ?s ?p ?o } LIMIT 5` | The rows appear; with a wrong password the status shows the store's 401 error and no password |
| Restart RobinSPARQL, select the connection and run again | The user name is still there; without `ABRDF_SECRET_ROBINSPARQL_<NAME>` in the environment the password is gone until typed again (OS-backed storage is #33) |
| Set the environment variable for that connection and restart | Queries sign in without typing the password |
| Delete the connection, then open `connections` file in the settings folder | No password anywhere in the file, and no entry for the deleted connection |

### RobinSPARQL: history window (#38) — pending

| Step | Expected result |
| --- | --- |
| Run a query on Fuseki, a failing one (wrong endpoint) and one on Oxigraph, then press History… | A window lists the three runs, newest first, each with date and time, connection, ok or failed, run time in ms and the first line of the statement |
| Click a run | The whole statement shows in the box below |
| Type part of an earlier statement, a connection name or an error word in the search box | The list narrows to the runs that contain every word; the status says "N of M run(s)" |
| Select a run and press Open (or double-click it) | The editor holds that statement and the tab switches to the run's connection; the window stays open |
| Select a run and press Delete, then Clear all | The run, then every run, is gone; close and start RobinSPARQL again and they stay gone |
| Run a query, close RobinSPARQL, start it again, open History… | The run is still listed with its time and connection (kept in `run-history.json` next to the workspace file) |

### RobinSPARQL: open and save query files (#32) — pending

| Step | Expected result |
| --- | --- |
| Press Open… and pick a `.rq` file | A file dialog filtered to query and RDF files; the text appears in the editor, the syntax is SPARQL 1.1, the status says "Opened name.rq." |
| Open a `.ru` file, then a `.ttl` file | The syntax changes to SPARQL Update, then Turtle |
| Edit the text and press Save… | The dialog suggests `query.rq` (or `.ru`, `.ttl` for that syntax); the file holds the editor text |
| Open a file you have no right to read | The status says it could not open it; the editor keeps its text |

### RobinSPARQL: import and export RDF (#76) — pending

Use a store you can lose data in (a scratch dataset), and keep a Turtle, an N-Quads and a JSON-LD file at hand.

| Step | Expected result |
| --- | --- |
| Leave the graph box blank, press Import RDF… and pick a `.ttl` file | The picker lists `.ttl`, `.nq` and `.jsonld` files; the status says "Imported N triples from name.ttl."; a `SELECT * WHERE { ?s ?p ?o }` shows them in the default graph |
| Type `http://example.org/g` in the graph box and import a `.nq` file, then a `.jsonld` file | The status ends with `into http://example.org/g.`; the triples are in that graph |
| Import a file with a syntax error | The status says "Error: Could not read name.ttl: … Nothing was imported."; the store is unchanged |
| Type `not a graph` in the graph box and import | The status says the graph must be an absolute IRI; nothing is sent |
| Press Export RDF…, name the file `out.nq` | The status says "Exported the data to out.nq."; the file holds every graph; with a graph typed in the box, only that graph |

### RobinSPARQL: comment and completion (#124)

| Step | Expected result |
| --- | --- |
| Select two or three lines of a query and press Comment | Each non-blank line starts with `#`; the selection stays on those lines |
| Press Uncomment | The markers go and the text is as before |
| Put the caret in a line (no selection) and press Ctrl+/ (Cmd+/ on macOS), then again | The line is commented, then uncommented. Ctrl+Z undoes it |
| Choose syntax RDF/XML and press Comment | Lines are wrapped in `<!-- -->`. With RDF/JSON the status says it has no comments |
| Type `SELECT ?name ?age { ?s ?p ?name FILTER(?` | A popup lists `?name`, `?age`, `?s`, `?p`. Keep typing `na` to narrow it; Enter inserts the choice |
| Type `<` after an IRI is in the query | The IRIs already used are offered |
| Type `rd` and press Ctrl+Space | `rdf:` and `rdfs:` are offered; choosing `rdfs:` adds `PREFIX rdfs: <...>` at the top |
| Type `LIM` and press Ctrl+Space | `LIMIT` is offered |
| Light and dark theme | The popup is readable in both |

### Morse: links between the same two entities (#39)

| Step | Expected result |
| --- | --- |
| On the Canvas add two entities of types that two link types can join (or one link type in both directions) and link them twice | Two arrows run side by side between the boxes, each with its own label, none on top of another |
| Click each arrow in turn | Each is selected on its own and the properties show its link name |
| Drag one box around | The arrows follow and stay apart |
| Export as SVG and open the file | The arrows are apart in the picture too |

### Morse: open a view from the first Morse (#41)

| Step | Expected result |
| --- | --- |
| Connect to a store holding entities that a view from the first Morse refers to, press Open view and choose the XML file (the file type list includes `*.xml`) | The entities that exist appear on the canvas, links between them are drawn, and the status says how many entities no longer exist |
| Press Save view | A save dialog asks for a new JSON file; the XML file is untouched |
| Choose a file that is not a Morse view (for example another XML file) | The status shows an error and the canvas is unchanged |

### Morse: rectangle selection (#39)

| Step | Expected result |
| --- | --- |
| On a Canvas with five or more entities, press on empty space and drag a rectangle over some of them | A dashed blue rectangle follows the mouse. On release the boxes it touches have a blue border and the status says how many are marked |
| Drag one marked box | All marked boxes move together and keep their distances; none goes past the top or left edge |
| Click on empty space or on an unmarked box | The marks clear |
| With Link mode on, press on empty space | No rectangle is drawn |

### UI: shared design tokens (#77) — pending

| Step | Expected result |
| --- | --- |
| Start Morse and RobinSPARQL after a build | Both start and look the same as before; this stage adds resources only |
| Switch the operating system between light and dark | Both apps follow it, as before |

### UI: restyled controls (#78) — pending

| Step | Expected result |
| --- | --- |
| Start Morse and RobinSPARQL in light and dark mode | Text is Inter at 13px, buttons are 28px high with a grey raised look, inputs and lists use one set of greys, nothing is clipped |
| Hover and press a button, a list item and a tab | Each shows a hover and a pressed colour; a selected list row is tinted with the accent |
| Tab to a text box and a combo box | A visible accent focus border |
| Open the Log pane, a tooltip and a combo box drop-down | They use the panel colours in both themes |
| Run a SELECT in RobinSPARQL | The results grid has a header row, hairline rows and a tinted selected row |

### Morse: collapse the Canvas side panes (#55)

| Step | Expected result |
| --- | --- |
| On the Canvas press Types | The entity types pane and its splitter disappear and the canvas widens; the button is no longer pressed |
| Press Properties | The properties pane disappears in the same way |
| Press either button again | The pane returns at the width it had, including after you dragged its splitter |
| Resize the window with a pane hidden | The canvas fills the free space |
| Hide the Properties pane, close Morse and start it again, connect and open the Canvas | The Properties pane is still hidden and its button is not pressed; Types is shown |

### Morse: table search (#51)

| Step | Expected result |
| --- | --- |
| On the Search tab press Table, add one entity box of a type with data and one condition, then Search | A grid lists the matching entities with a column for each attribute; the EQL box shows `SELECT * FROM <type> WHERE …`; the status counts rows |
| Paste that EQL into the EQL tab and run it | The same rows |
| Select two rows (Shift or Cmd/Ctrl click) and press Add to canvas | The two entities appear on the Canvas |
| Add a second entity box or a link and Search | The status explains that a table search needs one entity box and no links |
| Press Table again | The networks view comes back |

### Morse: zoom and pan the Canvas (#39)

| Step | Expected result |
| --- | --- |
| Hold Ctrl (Cmd on macOS) and turn the mouse wheel up over the Canvas | The picture grows in steps and the button beside Properties shows the zoom, up to 400% |
| Turn the wheel down | It shrinks, down to 25% |
| Turn the wheel without Ctrl | The Canvas scrolls as before |
| With the picture bigger than the pane, drag with the middle button | The Canvas pans with the mouse |
| While zoomed, drag a box, draw a rectangle and link two entities in Link mode | They work where the pointer is, not offset by the zoom |
| Press the zoom button | The zoom returns to 100% |

### Morse: drag tabs to reorder (#55)

| Step | Expected result |
| --- | --- |
| Connect, then press the left button on the Overview tab header, drag to the Search header and release | The Overview tab now sits where Search was and the others shifted left |
| Press the × of a tab | The tab closes and nothing is dragged |
| Restart Morse and connect to the same store | The tabs come back in the order you left them |
| Middle-click a header | The tab closes as before |

### Morse on Linux: tool tips stay inside the window

| Step | Expected result |
| --- | --- |
| On Linux (for example Hyprland or another Wayland compositor with blur), connect to Demo, open the Canvas, hover an entity box and click it | A small tool tip with the entity's address shows inside the window, no large blurred window appears, and the click selects the entity |
| Open a context menu on a box | The menu shows inside the window |

### Morse: animated layout (#118)

| Step | Expected result |
| --- | --- |
| Put several linked entities on the Canvas, drag them into a heap, then press Layout (or right-click the background, Layout) | The boxes glide to their new places in about half a second, slowing at the end, and the links follow them |
| Press Layout and press on the canvas while it moves | The boxes stop where they are; nothing jumps or flickers, and you can drag a box |
| Press Layout twice quickly | The second layout starts from where the boxes are and ends on the layout positions |
| Press Layout, then Clear | The canvas empties without error |

### Morse: a tab in its own window (#55)

| Step | Expected result |
| --- | --- |
| Press on a tab header and drag well below or outside the tab strip, then release | The tab leaves the strip and opens in a window of its own with the same content and title |
| Right-click another tab, choose Open in new window | The same happens without dragging |
| Use the tab's content in its window (for example run a search) | It works as it did in the strip |
| Close that window | The tab returns to the end of the strip and is in front, with its content as you left it |
| Disconnect while a tab is in its own window | The window closes |

### Morse: entity type pictures in the store (#40)

| Step | Expected result |
| --- | --- |
| On the Canvas pick an entity type in the palette, press Set image… and choose a small PNG | The picture shows in the palette and on boxes of that type; the status says it is kept in the store |
| Choose a picture over 192 KB | The status says it is too large; nothing changes |
| On a second computer (or after deleting the local `type-images` folder) connect to the same store and open the Canvas | The picture appears, and the status says how many were fetched |
| Press Remove image, then connect from the second computer again | The picture is gone there too |
| Before updating, set a picture with an older build, then connect with this build | The picture is sent to the store (status: "sent") |

### UI: entity-type palette (#79) — pending

| Step | Expected result |
| --- | --- |
| Open the demo Canvas in dark and then light mode | Person boxes are purple, Company teal, Project blue, City green; the same colours show in the type list; boxes have a faint tint of the colour |
| Open Search and add a Person and a Company box | The same colours as on the Canvas |
| Export the canvas as SVG and open it in a browser | White page, boxes outlined and tinted in the light-mode colours |

### UI: Morse shell (#80) — pending

| Step | Expected result |
| --- | --- |
| Connect to the demo | The top bar shows Morse and a chip with a green dot, the connection name and demo.nq; the rail lists five pages; the status bar shows the status line and the name |
| Click each rail icon | The matching tab comes to the front and its rail item is tinted; with no such tab one is opened |
| Click the chip | The Overview tab comes to the front |
| Use New tab, Settings and Disconnect in the top bar | They work as before; Disconnect returns to the connection screen, where the rail and chip are gone |
| Switch between light and dark | All bars and the rail follow the theme |

### UI: Canvas page layout (#81) — pending

| Step | Expected result |
| --- | --- |
| Open the Canvas tab at about 1000 and 1400 pixels wide | One toolbar: Add entity (accent), Link mode, icon buttons, with the file and export actions on the right; at the narrow width the left group wraps and nothing overlaps |
| Hover the icon buttons | Each shows a tooltip |
| Press Link mode, Types and Properties | They show as tinted when on; Types and Properties hide and show their panes |
| Look at Delete | It is red; deleting still works as before |
| Check the view file name | It shows at the bottom right next to the status line |

### UI: Search, Reports, EQL and Types page layout (#81) — pending

| Step | Expected result |
| --- | --- |
| Open Search | Search is the accent button; Add entity, Add link, Table and Add to canvas are plain; the pattern and results share the width in proportion, nothing is clipped at 1000 pixels wide |
| Open Reports with an entity selected on a canvas | What it owns is the accent button, the title is at the right, the found list sits in a panel |
| Open EQL, press Run | Run is the accent button; the status is at the right of the toolbar; results and the editor use the width |
| Open Types, select a type | Name, Parent type and Attributes are labelled above their fields; Save is accent, Delete type is red |

### UI: connection screen (#82) — pending

| Step | Expected result |
| --- | --- |
| Start Morse | A Connections panel on the left lists saved connections with a short description under each name; the form on the right has a label above every field and the window width is used |
| Press Demo | The name and the file path appear in their labelled fields; Connect is the only accent button |
| Resize the window to 1000 pixels wide | Nothing is clipped; the password hint fits |
| Open the window in light and dark mode | Both readable |

### Inspector and empty states (stage 6, #83) — pending

| Step | Expected result |
| --- | --- |
| Select an entity on the Canvas | Inspector shows name, a type chip in the type colour, attributes, links and identifier |
| Clear the selection | Inspector shows 'Nothing selected' with one line of help |
| Open the Overview tab | Card shows connection name, short endpoint (no file:/// URI) and namespace |
| Open EQL before running anything | Results area says 'No results yet'; after a run it shows the table |

### RobinSPARQL shared shell (stage 7, #84) — pending

| Step | Expected result |
| --- | --- |
| Open RobinSPARQL | Top bar shows the product name, a connection chip with the short endpoint and History; Run is the only accent button |
| Press the chip | The connection form opens and closes; the chip shows the name of the profile this tab uses |
| Open the Syntax list | Names read SPARQL 1.1 query, Turtle, RDF/XML and so on, not SparqlQuery11 |
| Type a query in dark and in light | Keywords, numbers and variables are readable in both; switching theme restores the colours |
| Run a query | The count line is in the status bar; Copy as CSV and Export sit above the grid |

### Visual check and style guide (stage 8, #86) — pending

| Step | Expected result |
| --- | --- |
| Run scripts/update-golden.sh | Six pictures in tests/ui-golden are rewritten and look right |
| Change a colour token, run ABRDF_GOLDEN=1 dotnet test | The visual check fails and names the picture and the share of changed pixels |
| Read docs/ui-style.md | The rules match how the views are written |

### Entity type colour (#99) — pending

| Step | Expected result |
| --- | --- |
| Select a type in the Canvas type list and press a colour swatch | The swatch, the boxes on the canvas and the Search and Reports pictures use that colour in both themes |
| Close and reopen Morse | The colour is still chosen |
| Press Use the default colour | The type goes back to its palette colour |
| Export the canvas as SVG | The boxes use the chosen colour |

### Empty states on Search and Reports — pending

| Step | Expected result |
| --- | --- |
| Open Search before running | The right side says No results yet and what to do; after Search the network appears |
| Open Reports before running | The right side says No report yet and what to do |

### Colour on the Types page — pending

| Step | Expected result |
| --- | --- |
| Select an entity type on the Types page and click a colour. | Canvas, Search and Reports use the new colour for that type. |
| Click Use the default colour. | The type goes back to its automatic colour. |

## Pending manual checks

Checks added by change fragments since the last release; fold them into the sections above when you run them.

### Morse: the last tab of a kind stays (#131)

| Step | Expected |
| --- | --- |
| Connect and look at the six tabs | None has a × button; the right-click menu's Close is greyed out; middle-click does nothing |
| New tab, Canvas | Both Canvas tabs show a ×; the other tabs still do not |
| Close one Canvas tab | The other Canvas tab loses its × again |

### UI: form column width (#134)

| Step | Expected |
| --- | --- |
| Maximise the window and open the Types tab, entity types then link types | The form fields are about 600 px wide and sit at the left; the type list stays on the left of them |
| Open the connection screen at full width | The same width limit and left alignment |
| Narrow the window below 600 px | The fields shrink with the window |

### Morse: link type pickers (#136)

| Step | Expected |
| --- | --- |
| Types, Link types, New link type; open From types | A list with a tick box per entity type; the button says Any type until one is ticked |
| Tick Person and Company under From types, one type under To types, name the link and Save | The link type is saved; select it again and the same boxes are ticked |
| Delete an entity type that a link type uses, then select that link type | The deleted type is listed ticked as "(no longer exists)"; untick it and Save |

### Morse: connection screen buttons (#140)

| Step | Expected |
| --- | --- |
| Open the connection screen in a wide, then a narrow window, in light and dark | Connect, Test and Save are on one row; Open file, New file, Demo, the graph box and Import RDF are on the next and wrap in a narrow window; nothing overlaps |

### Morse: fixed connection window (#142)

| Step | Expected |
| --- | --- |
| Start Morse | The connection screen is in a 1000 by 640 window that cannot be dragged larger and whose maximise button does nothing |
| Connect | The window can be resized and maximised |
| Disconnect | The window returns to 1000 by 640 and is fixed again |

### Morse: Search canvas height (#144)

| Step | Expected |
| --- | --- |
| Open the Search tab | The pattern canvas fills most of the page height; the form below is a short strip; the hint is in the middle of the visible canvas |
| Drag the splitter between canvas and form | They resize; the form keeps a small minimum |

### Morse and RobinSPARQL: narrow windows (#146, #147, #148, #151, #152)

| Step | Expected |
| --- | --- |
| Drag the Morse window to its smallest size, open Canvas | One toolbar row, scrolls sideways; the canvas keeps most of the window |
| Try to shrink either window further | It stops at the minimum size |
| RobinSPARQL at its smallest size | Title, connection chip, Graph IRI box and buttons do not overlap |
| Morse Reports at the smallest size | Filters and inspector scroll; the buttons below are not covered |

### Small windows and highlight colours (#149, #150, #153)

| Step | Expected |
| --- | --- |
| RobinSPARQL at its smallest size with the connection form open | Editor toolbar on one row; Run and results visible |
| Hover "# +" and "# −" | Tooltips say comment and uncomment |
| Morse Search at the smallest size, drag the splitter both ways | Columns never draw over each other |
| Type a query in EQL and RobinSPARQL, both themes | Keywords are blue and readable |

### RobinSPARQL: the demo file answers plain queries (#160)

| Step | Expected |
| --- | --- |
| Point a connection at `samples/demo.nq` (a copy) and run `SELECT * WHERE { ?s ?p ?o } LIMIT 3` | Three rows |

### Morse: deleting a type asks first (#161)

| Step | Expected |
| --- | --- |
| Open the demo, Types tab, select Person, press Delete type | A dialog names the number of entities and links that will go |
| Press Cancel, or press Escape or Enter | Nothing is deleted |
| Press Delete type again, then Delete | The type, its entities and their links are gone |
| Select a link type and press Delete | A dialog names the number of links |

### Morse and RobinSPARQL: deleting a connection asks first (#164)

| Step | Expected |
| --- | --- |
| Save a second connection with a password, press Delete | A dialog names the connection and says its saved password goes too |
| Press Cancel, or Escape or Enter | The connection and password are kept |
| Press Delete again, then Delete | The connection is gone |
| With one connection left, press Delete | No dialog; the connection stays |

### Morse: type preview beside the Types form (#133)

| Step | Expected |
| --- | --- |
| Open the Types tab in a wide window and select an entity type. | A Preview panel to the right of the form shows the type name in its Canvas colour and its attributes. |
| Edit the name, add an attribute, or pick another colour. | The preview updates at once. |
| Narrow the window below about 1000 px. | The preview hides and the form keeps its width. |

### Morse: toolbar scrollbar does not cover buttons (#168)

| Step | Expected |
| --- | --- |
| Open the Canvas tab and shrink the window to its smallest size (900 x 560). | A scrollbar appears under the toolbar. |
| Look at the Add entity, Link mode and Open view buttons. | No button is covered by the scrollbar, and scrolling the toolbar reaches every button. |

### Client downloads: icons, .app bundle and installers (#173)

Use the archives from a Client builds run (or a release). Unsigned builds, so expect the platform warning on first launch.

| Step | Expected |
| --- | --- |
| macOS: unzip `AbRdfSuite-Morse-<version>-osx-arm64.zip` (or `osx-x64` on Intel), drag `Morse.app` to Applications, right-click, Open, Open | Morse starts; the Dock and the app switcher show the indigo triangle icon; the demo dataset loads from the bundle |
| macOS: repeat with `RobinSPARQL.app` | RobinSPARQL starts with the teal icon |
| Linux: extract the tar.gz, run `./install.sh` | The app appears in the application menu with its icon and starts; `./install.sh --uninstall` removes the entry |
| Windows: unzip, double-click `AbRdfSuite.Morse.exe` | The file and the taskbar show the app icon; the app starts |
| Windows: run `powershell -ExecutionPolicy Bypass -File install.ps1` | A Morse entry appears in the Start menu and starts the app; `-Uninstall` removes it |

### Installers: setup.exe, AppImage and dmg (#180)

| Step | Expected |
| --- | --- |
| Windows: double-click `AbRdfSuite-Morse-<version>-win-x64-setup.exe`, accept the SmartScreen warning, finish the wizard | Morse is installed without an administrator prompt, a Start menu entry exists and Morse opens from the last page |
| Windows: Settings, Apps, uninstall Morse | The Start menu entry and the install folder are gone |
| Linux: `chmod +x` the `.AppImage` and double-click it | Morse opens with its icon; nothing is written outside the home folder |
| macOS: open the `.dmg`, drag Morse onto Applications, eject, right-click the app, Open | Morse opens after the Gatekeeper prompt |

### Ask in English: draft EQL from a question (#19)

| Step | Expected |
| --- | --- |
| Open Settings and set the assistant command to `ollama run <a model you have>` (or a server and model) and save; connect to `samples/demo.nq` with namespace `http://example.org/demo#` and open the EQL tab | The **Ask in English** panel is there |
| Type *Which people are older than 40?* and press **Draft EQL** | The status says the model is being asked, then a draft appears; nothing has run and the Results tab is empty |
| Press **Run draft** | The people are listed; the Generated SPARQL tab shows what was sent |
| Ask *Remove everyone called Alan Reed* | The draft is shown with a tick box saying it would change data; **Run draft** stays off until it is ticked, and editing the text clears the tick |
| Clear the model settings and press **Draft EQL** | The status says no model is set up |
| Point the server setting at a port nothing listens on | The status says the server could not be reached; the editor and results are untouched |

### MCP server over HTTP: add it to Claude Code (#191)

| Step | Expected |
| --- | --- |
| Run `abrdf-mcp --file samples/demo.nq --http 8765`, then add the server to Claude Code with `claude mcp add --transport http abrdf http://127.0.0.1:8765/mcp` | The tools appear and `describe_schema` works |

### Morse: EQL highlighting stays readable after switching theme (#199)

| Step | Expected |
| --- | --- |
| Open Morse in the dark theme, go to the EQL tab and type `SELECT name FROM Person WHERE age > 40;` | Keywords are light blue on the dark editor |
| Open Settings and switch to the light theme with the EQL tab open | Keywords (`SELECT`, `FROM`, `WHERE`) turn dark blue and are easy to read on the pale background |
| Switch back to dark, then to light again | The colours follow the theme each time |

### Import warns about rewritten IRIs (#215)

| Step | Expected |
| --- | --- |
| Import a Turtle file containing `<http://example.org> <http://example.org/p> "x" .` | The import message ends with a warning that `<http://example.org>` is stored as `<http://example.org/>` |
| Import a file whose IRIs are all in stored form | No warning |

### Canvas delete asks first (#238)

| Step | Expected |
| --- | --- |
| Select an entity on the canvas and press Delete (button, then the Delete key, then Backspace, then right-click Delete) | Each time a question names the entity and says it cannot be undone |
| Press Cancel | The entity and its links stay on the canvas and in the store |
| Select a link and press Delete, then confirm | The link is deleted; the entities stay |

### RobinSPARQL export to an unwritable file (#246)

| Step | Expected |
| --- | --- |
| Run a query, choose Export, and save over a read-only file (or into a read-only folder) | The status line says "Could not export: ..." and RobinSPARQL keeps running |

### Saved passwords survive a restart on each system (#33)

| Step | Expected |
| --- | --- |
| Windows: connect in Morse to an endpoint that needs a user name, typing the password in the form. Close and reopen Morse. | The connection works without asking for the password again. `%APPDATA%\AbRdfSuite\credentials.dat` exists and does not contain the password in readable form. |
| macOS: repeat. Then open Keychain Access and search for `AbRdfSuite`. | The connection works after the restart; an `AbRdfSuite` entry for the connection key exists. |
| Linux with GNOME Keyring or KWallet and `libsecret-tools`: repeat, then run `secret-tool lookup service AbRdfSuite account "morse:<connection name>"`. | The connection works after the restart and the command prints the password. |
| Linux without `secret-tool`: repeat. | The password is asked for again after a restart; nothing is written to disk. |
| Delete the connection in RobinSPARQL. | The saved password entry is gone from the system store. |

### MCP server: connect a client to a real store (#42)

| Step | Expected |
| --- | --- |
| Register `abrdf-mcp --endpoint <your Fuseki or Oxigraph query URL> --namespace <iri>` as a stdio server in an MCP client (see `src/AbRdfSuite.Mcp/README.md`) | The client lists three tools: `describe_schema`, `run_eql`, `run_sparql` |
| Ask the client for the schema, then a `SELECT` over one type | Types, attributes and rows come back |
| Ask it to delete an entity | The call is refused as read-only and the data is unchanged |

### Change sets: propose, then approve against a real store (#45)

| Step | Expected |
| --- | --- |
| Start `abrdf-mcp --endpoint <query url> --update-endpoint <update url> --changes ./changes --namespace <iri>` in an MCP client and ask the agent to add an entity with `propose_change` | The agent gets an id and the SPARQL Update; the store has not changed |
| Run `abrdf-mcp changes show <id> --changes ./changes` | The EQL and the SPARQL Update are shown |
| Run `abrdf-mcp changes approve <id> --changes ./changes --endpoint <query url> --update-endpoint <update url>` | The entity now exists in the store; `list_changes` shows the set as approved |
| Propose another change and reject it | The store is unchanged; `list_changes` shows it as rejected with the reason |

### Changes tab: review what an AI client proposed (#46)

| Step | Expected |
| --- | --- |
| Start `abrdf-mcp` with `--changes <folder>` against a store, set the same folder in Morse under Settings, and ask the agent to propose adding a person, changing an age and deleting another | Nothing changes in the store |
| Connect Morse to the same store, open **New tab → Changes** | The proposal is listed; the Graph tab shows the new entity (+), the changed one (~) and the removed one (−) with its links dashed, and the Values tab lists old and new values |
| Press **Approve and apply** | The store has all three changes; the proposal leaves the list; the activity log shows who applied it |
| Propose another, type a reason and press **Reject** | The store is unchanged; tick *Show decided too* to see it with the reason under Decision |
| Propose a change, then change the same data in the canvas before approving | The diff shows the current values; if the store refuses the update, the status says so and nothing is applied |

### VS Code extension: install the packaged `.vsix` (#49)

| Step | Expected |
| --- | --- |
| Download the `vscode-eql-vsix` artefact from a CI run and run `code --install-extension vscode-eql-0.1.0.vsix`. | VS Code reports the extension is installed. |
| Open a `.eql` file, for example `editors/vscode-eql/samples/golden.eql`. | The language shows as EQL; keywords, data types, strings, IRIs and numbers are coloured. |

## Covered by automated tests

These checks used to be done by hand. A test now runs every step that is not listed as still manual. The Morse and
RobinSPARQL tests run headless; the store tests use the real HTTP connector against a local port that is closed (a
stopped store) or accepts connections and never answers (a paused or firewalled store), with a short real HTTP timeout.

| Check | Test |
| --- | --- |
| Morse: errors while dropping or linking are shown, not fatal (#206) | `StoreFailureViewTests` in `AbRdfSuite.Morse.Tests`: drop a type and drag a link while the store is stopped, then hung, then back |
| Store timeouts are reported as timeouts (#218): query on a paused store, and Cancel | `RealStoreTimeoutTests` in `AbRdfSuite.AppCore.Tests` |
| Store timeouts are reported as timeouts (#218): Test in the connection dialog | `ConnectionFailureViewTests` in `AbRdfSuite.Morse.Tests`. The timeout is the exception `HttpClient` throws, because the app fixes that timeout at 100 s; a real firewalled port is not exercised |
| Approving on a slow store (#232) | `RealStoreTimeoutTests.Approving_a_change_on_a_hung_store_...`: times out, stays pending, approves once the store is back |
| Test on a damaged or locked local file (#228) | `ConnectionFailureViewTests.Test_on_a_damaged_local_file_...` (Morse) and `ViewAndFileStoreTests` (the query workbench behind a RobinSPARQL tab; the window itself is not driven) |
| MCP server over HTTP (#191): tool list, refusing `--bind 0.0.0.0` without a token, 401 without and tools with the bearer header | `CommandLineTests` in `AbRdfSuite.Mcp.Tests`, which starts the real `abrdf-mcp` program. Adding it to Claude Code stays manual (above) |
| macOS Keychain: password stored through standard input (#207): save `p"w\1 é`, read it back with a new store object, no password in the process list, item filed under `AbRdfSuite` | `RealCredentialStoreTests.The_macos_keychain_stores_and_reads_back_...` in `AbRdfSuite.AppCore.Tests`, run by the `OS checks` workflow on a macOS runner. It uses the store class, not the Morse form; the form's use of the credential store is covered by `WindowTests` in `AbRdfSuite.RobinSparql.Tests` |
| Windows: `credentials.dat` is backed up when damaged (#204) | `RealCredentialStoreTests` on the Windows runner |
| Linux Secret Service stores and reads back a password through `secret-tool` (#33, Linux row) | `RealCredentialStoreTests` in the `OS checks` workflow with an unlocked keyring on a private session bus |
