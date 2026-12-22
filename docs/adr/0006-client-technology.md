# ADR 0006: Client technology

- Status: accepted (working choice, confirmed by the spike below)
- Date: 2026-12-22

## Context

Issue #37 asks which UI stack carries the clients: RobinSPARQL first (#38), then Morse (connection manager, EQL and DDL
editors, graph view). The requirements come from the project goals and from #38, #43 and #52:

- runs on Windows, Linux and macOS, as a self-contained download;
- open-source dependencies only;
- uses the Ariadne and EQL libraries in-process;
- small team, so the least new technology wins;
- demonstrable.

## Options

| Option | For | Against |
| --- | --- | --- |
| Avalonia (desktop, C# and XAML) | Cross-platform desktop. Closest to the existing WPF and XAML code. No server. AvaloniaEdit (MIT) loads the `.xshd` highlighting. | Smaller ecosystem than WPF. Ribbon and docking controls need replacements. |
| Web UI (Blazor, or React over an ASP.NET API) | Easy to share and demonstrate. Many graph libraries. | Needs a server and a sign-in and secrets story for private stores. Blazor Server has no offline mode. React adds a second language. |
| .NET MAUI | Microsoft-backed. | No Linux desktop target. |
| WPF on modern .NET | Quickest port. | Windows only. |
| Uno Platform | Desktop and web from one codebase. | Heavier and less proven than this project needs. |

## Decision

Build the clients on **Avalonia**, keeping the UI thin:

- `AbRdfSuite.AppCore` holds everything that is not drawing: connection profiles, the query workbench, view-models and
  graph layout. It references no UI package, so a web front end or a command-line tool can reuse it.
- Each client project (`AbRdfSuite.RobinSparql` now, Morse later) holds only views and moves data between controls and
  view-models.
- Secrets are never part of a profile. A profile names a credential key, and the secure store (#19) resolves it.

If Avalonia turns out wrong, only the thin view projects are thrown away.

## Spike result

The spike (#38) built the first client end to end and checked the riskiest parts:

- **Editor and highlighting:** `Avalonia.AvaloniaEdit` 12.0.0 (MIT) loads the legacy `.xshd` files unchanged. One
  catch: the files import each other by definition name (SPARQL 1.1 imports `SparqlQuery10` and `Turtle`), so the
  client registers all of them under the name in their root element before the first load. Nine definitions are ported
  (SPARQL query 1.0 and 1.1, SPARQL update, Turtle, N3, N-Triples, N-Quads, TriG, RDF/XML, RDF/JSON); all load in a test.
- **Results:** `Avalonia.Controls.DataGrid` shows the table, with columns made at run time.
- **Testing:** `Avalonia.Headless` runs the real window inside xUnit v2 with no display. The `Avalonia.Headless.XUnit`
  package needs xunit v3, so the tests drive the headless session directly.
- **Graph view:** Microsoft Automatic Graph Layout (`Microsoft.Msagl`, MIT) has no UI dependency. `GraphLayout` in
  `AppCore` turns network search results into boxes and routed lines in a few lines of code, tested for overlaps and
  layer order. The client then only draws them on a canvas. `AvaloniaGraphControl` also exists, but the shared layout
  keeps the choice open and works for any UI. Drawing and interaction (expand node, filter by link type) are #42.
- **Licences:** all packages pulled in pass the CI licence allowlist (MIT, plus BSD-3-Clause for ANGLE natives).
- **Not done:** a run against a real Fuseki. No Java or Docker is available on the build machine. The HTTP connector
  is covered by its own tests, and the Testcontainers run is #20.

## Consequences

- #38, #39, #40, #41 and #42 build on Avalonia and `AppCore`.
- Ribbon and docking from the legacy UI are not reproduced. Clients use a plain menu, toolbar and tabs.
- Release packaging (#43) uses `dotnet publish` self-contained single-file builds per operating system.
- A web client stays possible later on top of `AppCore`.
