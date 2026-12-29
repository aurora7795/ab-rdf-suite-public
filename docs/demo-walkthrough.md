# Demo walkthrough

A ten-minute tour of Morse using the sample data, with no triple store and no network. If you have not run Morse yet,
do [getting started](getting-started.md) steps 1 to 3 first.

The sample is a small company network: 3 cities, 3 companies, 3 projects and 6 people, joined by five kinds of link
(`worksFor`, `manages`, `knows`, `locatedIn`, `funds`). The files are `samples/demo.nq` (data and types) and
`samples/demo.morseview.json` (a saved layout). [demo.md](demo.md) describes them.

Prefer to watch first? The [45-second screencast](images/morse-demo.gif) follows one question through the data: which
engineer at Acme Robotics is under 30? Every frame is rendered by Morse itself from `samples/demo.nq`, so no desktop or private data is in it;
`scripts/make-screencast.sh` rebuilds it, and the RobinSPARQL clip too.

## 1. Connect to the demo

In the connection manager press **Demo**, then **Save** and **Connect**. The status chip at the top shows
*Demo demo.nq* when you are connected.

## 2. The canvas

Open the **Canvas** tab, choose **Recent views** and pick `demo.morseview.json`. All 15 entities appear, laid out.

![The Morse canvas with the demo network, dark theme](images/dark-morse-canvas.png)

Things to try:

- Drag a box to move it.
- Double-click an entity to see and edit its properties.
- Add a person from the palette on the left.
- Switch on **Link mode** and drag from one entity to another to join them.

## 3. Search as a pattern

Open **Search**. Drag `Person` onto the pattern, then `Company`. Switch on **Link mode** and drag from the person to the
company. In the form below, give the link the type `worksFor` and add the condition `role` = `Engineer` to the person.
Press **Search**.

![The Search tab with a Person worksFor Company pattern, light theme](images/light-morse-search.png)

Two networks come back, and the EQL that was generated is shown under the form, so you can learn the language from your
own searches. Pick a network to draw it, then **Add to canvas**.

## 4. Reports

Select *Nova Energy* on the canvas, open **Reports** and press **What it owns**: its projects and what they lead to.
Select *Robot arm* and press **Who owns it**: Acme Robotics, then the people who manage it.

![The Reports tab listing what Nova Energy owns, dark theme](images/dark-morse-reports.png)

## 5. EQL

Open **EQL** and run:

```sql
SELECT name FROM Person WHERE age > 40;
```

Three people come back. [eql-grammar.md](eql-grammar.md) describes the language.

![The EQL tab with a query and its results, light theme](images/light-morse-eql.png)

## 6. Types

Open **Types** to see the four entity types and five link types, and add an attribute to one. **Canvas, Export** writes
a PNG, SVG, N-Triples or CSV.

![The Types tab showing the attributes of Person, dark theme](images/dark-morse-types.png)

## RobinSPARQL

For plain SPARQL, run `dotnet run --project src/AbRdfSuite.RobinSparql`, add a connection to your store and write
queries in the editor. A [25-second screencast](images/robinsparql-demo.gif) shows a query and its results. Results show as a grid, text, CSV or HTML, and you can export them.

![RobinSPARQL with a query and its results, light theme](images/light-robinsparql.png)

## Start again

Close Morse and delete the `demo` folder in the application data folder: `~/Library/Application Support/AbRdfSuite/demo`
on macOS, `%APPDATA%\AbRdfSuite\demo` on Windows, `~/.config/AbRdfSuite/demo` on Linux.
