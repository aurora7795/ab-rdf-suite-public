# Running the clients

Morse (Ariadne client) and RobinSPARQL (SPARQL client) are Avalonia desktop programs. They run on Windows, macOS and
Linux. You need the .NET 11 SDK (`dotnet --version` should start with 11).

## From source on Windows (PowerShell)

First time:

```powershell
git clone https://github.com/aurora7795/ab-rdf-suite-public.git
cd ab-rdf-suite-public
dotnet run --project src/AbRdfSuite.Morse
```

Later, to get the newest version:

```powershell
cd ab-rdf-suite-public
git pull
dotnet run --project src/AbRdfSuite.Morse
```

For RobinSPARQL use the other project:

```powershell
dotnet run --project src/AbRdfSuite.RobinSparql
```

The first run restores packages and takes a minute. Start from the repository folder, since `dotnet run` finds the
project from there.

## From a zip

Each build of the clients can be published as a zip that needs only the .NET 11 runtime (no SDK, no source):

```powershell
dotnet publish src/AbRdfSuite.Morse -c Release -r win-x64 --self-contained false -o publish/Morse
dotnet publish src/AbRdfSuite.RobinSparql -c Release -r win-x64 --self-contained false -o publish/RobinSparql
publish\Morse\AbRdfSuite.Morse.exe
```

Builds that bundle the runtime, so nothing needs installing, are [#14](https://github.com/aurora7795/ab-rdf-suite-public/issues/14).

## See Morse working with no server

1. Start Morse and press **Demo**, then **Save** and **Connect**.
2. On the **Canvas** tab, choose **Recent views** and pick `demo.morseview.json`.
3. Try the Search, Reports, EQL and Types tabs.

The steps for each tab are in [demo.md](demo.md).

## Use a real store

Morse and RobinSPARQL talk to Fuseki or Oxigraph over HTTP: give the query endpoint (and update endpoint) in the
connection manager. [connecting-stores.md](connecting-stores.md) lists the endpoints and how credentials are kept, and
[backend.md](backend.md) describes the Docker setup for local stores.
