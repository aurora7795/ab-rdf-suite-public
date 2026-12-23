# Demo: Morse with no server

For a guided tour with screenshots see [demo-walkthrough.md](demo-walkthrough.md). This page is the reference for the sample files.

Morse can run from a file, so a demonstration needs no Fuseki, Oxigraph or network. The sample data is a small company
network: 3 cities, 3 companies, 3 projects and 6 people, joined by 5 kinds of link (`worksFor`, `manages`, `knows`,
`locatedIn`, `funds`). The files are in `samples/` and also ship next to the Morse program.

| File | What it is |
| --- | --- |
| `samples/demo.nq` | The data and its types, as an N-Quads file |
| `samples/demo.morseview.json` | A saved view that puts all 15 entities on the canvas, laid out |

## Show it in six steps

1. Start Morse and press **Demo** in the connection manager. It copies the sample files to
   `AbRdfSuite/demo` in your application data folder (so changes you make never touch the originals) and fills in the
   connection. Press **Save**, then **Connect**.
2. **Canvas**: open **Recent views** and pick `demo.morseview.json`. Drag a box, double-click an entity to see and edit it,
   use the palette to add a person, drag from one entity to another in link mode to join them.
3. **Search**: drag `Person` onto the pattern, then `Company`. Switch on **Link mode** and drag from the person to the
   company. In the form below, give the link the type `worksFor` and add a condition `role` = `Engineer` to the person.
   Press **Search**. Two networks come back, with the EQL shown. Pick one to draw it, then **Add to canvas**.
4. **Reports**: select *Nova Energy* on the canvas, open **Reports**, press **What it owns** (its projects and what
   they lead to). Select *Robot arm* and press **Who owns it** (Acme Robotics, then the people who manage it).
5. **EQL**: run `SELECT name FROM Person WHERE age > 40;` (three people).
6. **Types**: see the four entity types and five link types, and add an attribute to one. **Canvas → Export** writes a PNG,
   SVG, N-Triples or CSV.

To start again, close Morse and delete the `demo` folder in the application data folder
(`~/Library/Application Support/AbRdfSuite/demo` on macOS, `%APPDATA%\AbRdfSuite\demo` on Windows,
`~/.config/AbRdfSuite/demo` on Linux).

## Use your own file

**Open file…** takes any `.nq` or `.nt` file, and **New file…** starts an empty one. Set the Ariadne namespace to use the
Canvas, Search, Reports and Types tabs. The file is rewritten as N-Quads after every change.

## Remaking the sample

The sample is made by `DemoDataset` in `AbRdfSuite.AppCore`. To rebuild it (for example after changing the data), run:

```bash
ABRDF_WRITE_DEMO=1 dotnet test tests/AbRdfSuite.AppCore.Tests --filter "FullyQualifiedName~DemoFileTests"
```

A test opens the committed files and checks that every tab works on them, so a stale sample fails the build.

## Not in the demo yet

Entity type pictures are kept in the store as `foaf:depiction` statements on the type (up to 192 KB each) and cached on each computer (#40), but the sample file has none, so the demo shows coloured boxes. Release builds
that bundle the runtime, so a demo machine needs nothing installed, are [#14](https://github.com/aurora7795/ab-rdf-suite-public/issues/14).
