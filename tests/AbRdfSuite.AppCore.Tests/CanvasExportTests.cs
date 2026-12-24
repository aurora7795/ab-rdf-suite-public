using System.Xml.Linq;
using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;
using IoPath = System.IO.Path;

namespace AbRdfSuite.AppCore.Tests;

public sealed class CanvasExportTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector store = new();
    private readonly string folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-export-" + Guid.NewGuid().ToString("N"));

    public CanvasExportTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        store.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    private async Task<EntityCanvasViewModel> SeedAsync()
    {
        var editor = new SchemaEditor(store, Ns);
        await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string"), new AttributeDraft(string.Empty, "age", "integer")]);
        await editor.CreateLinkTypeAsync("knows", false, ["Person"], ["Person"]);
        var canvas = new EntityCanvasViewModel(store, Ns);
        await canvas.RefreshAsync();
        foreach (var (name, age) in new[] { ("Ann \"the\" <b>", "40"), ("Bob, Jr", "12") })
        {
            var form = new EntityFormViewModel(canvas.Palette.Single());
            form.Fields.Single(f => f.Name == "name").Text = name;
            form.Fields.Single(f => f.Name == "age").Text = age;
            Assert.True(await canvas.AddEntityAsync(form), canvas.Status);
        }

        Assert.True(await canvas.LinkAsync(canvas.Nodes[0], canvas.Nodes[1], canvas.LinkTypes.Single()), canvas.Status);
        return canvas;
    }

    [Fact]
    public async Task The_svg_is_well_formed_xml_with_a_box_per_entity_and_a_line_per_link()
    {
        var canvas = await SeedAsync();
        var path = IoPath.Combine(folder, "c.svg");

        Assert.True(canvas.ExportSvg(path));

        var svg = XDocument.Load(path);
        XNamespace ns = "http://www.w3.org/2000/svg";
        Assert.Equal(2, svg.Descendants(ns + "rect").Count(r => r.Attribute("rx") is not null));
        Assert.Single(svg.Descendants(ns + "line"));
        Assert.Contains(svg.Descendants(ns + "text"), t => t.Value == "Ann \"the\" <b>");
    }

    [Fact]
    public async Task Triples_are_written_as_valid_n_triples_with_escaped_literals_and_the_link()
    {
        var canvas = await SeedAsync();
        var path = IoPath.Combine(folder, "c.nt");

        Assert.True(await canvas.ExportTriplesAsync(path), canvas.Status);

        var lines = File.ReadAllLines(path);
        Assert.NotEmpty(lines);
        Assert.All(lines, l => Assert.EndsWith(" .", l, StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("\"Ann \\\"the\\\" <b>\"", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("knows", StringComparison.Ordinal) && l.Contains(canvas.Nodes[1].Id, StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("\"40\"^^<http://www.w3.org/2001/XMLSchema#integer>", StringComparison.Ordinal));

        // The file loads back into a store as the same number of statements.
        using var copy = new InMemoryStoreConnector();
        await copy.UpdateAsync("INSERT DATA {\n" + File.ReadAllText(path) + "}");
        var count = await copy.QueryAsync("SELECT (COUNT(*) AS ?n) WHERE { ?s ?p ?o }");
        Assert.Equal(lines.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), count.Rows[0]["n"]);
    }

    [Fact]
    public async Task A_csv_extension_writes_csv_with_quoting()
    {
        var canvas = await SeedAsync();
        var path = IoPath.Combine(folder, "c.csv");

        Assert.True(await canvas.ExportTriplesAsync(path));

        var text = File.ReadAllText(path);
        Assert.StartsWith("subject,predicate,object,kind,datatype,language\r\n", text, StringComparison.Ordinal);
        Assert.Contains("\"Bob, Jr\",literal", text, StringComparison.Ordinal);
        Assert.Contains("\"Ann \"\"the\"\" <b>\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_cannot_be_written_is_reported_not_thrown()
    {
        var canvas = await SeedAsync();

        Assert.False(canvas.ExportSvg(IoPath.Combine(folder, "missing", "c.svg")));
        Assert.StartsWith("Error:", canvas.Status, StringComparison.Ordinal);
        Assert.False(await canvas.ExportTriplesAsync(IoPath.Combine(folder, "missing", "c.nt")));
    }

    [Fact]
    public async Task A_store_timeout_during_triple_export_is_reported_not_thrown()
    {
        var canvas = new EntityCanvasViewModel(new TimingOutStore(), Ns);
        canvas.Nodes.Add(new CanvasNode(Ns, "e1", "Person"));

        Assert.False(await canvas.ExportTriplesAsync(IoPath.Combine(folder, "t.nt")));
        Assert.Equal("Error: the store did not answer in time.", canvas.Status);
    }

    private sealed class TimingOutStore : AbRdfSuite.Ariadne.Connectors.IStoreConnector
    {
        public Uri? DefaultGraph => null;

        public Task<AbRdfSuite.Ariadne.Connectors.QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) =>
            Task.FromException<AbRdfSuite.Ariadne.Connectors.QueryResult>(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
