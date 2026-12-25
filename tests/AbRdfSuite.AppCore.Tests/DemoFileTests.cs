using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;
using IoPath = System.IO.Path;

namespace AbRdfSuite.AppCore.Tests;

public sealed class DemoFileTests
{
    private static string Samples()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(IoPath.Combine(dir.FullName, "samples")))
        {
            dir = dir.Parent;
        }

        return IoPath.Combine(dir!.FullName, "samples");
    }

    /// <summary>Run with ABRDF_WRITE_DEMO=1 to remake the committed files in <c>samples</c>.</summary>
    [Fact]
    public async Task The_sample_files_can_be_remade_on_request()
    {
        if (Environment.GetEnvironmentVariable("ABRDF_WRITE_DEMO") != "1")
        {
            return;
        }

        var nq = IoPath.Combine(Samples(), DemoDataset.FileName);
        File.Delete(nq);
        using var store = new LocalStoreConnector(nq);
        var canvas = await DemoDataset.BuildAsync(store);
        canvas.SaveView(IoPath.Combine(Samples(), DemoDataset.ViewName));
    }

    private static string Copy()
    {
        var folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-demo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        foreach (var name in new[] { DemoDataset.FileName, DemoDataset.ViewName })
        {
            File.Copy(IoPath.Combine(Samples(), name), IoPath.Combine(folder, name));
        }

        return folder;
    }

    [Fact]
    public async Task Every_part_of_the_client_works_on_the_committed_sample()
    {
        var folder = Copy();
        try
        {
            using var store = new LocalStoreConnector(IoPath.Combine(folder, DemoDataset.FileName));
            var canvas = new EntityCanvasViewModel(store, DemoDataset.Namespace, null, new RecentFiles(IoPath.Combine(folder, "recent.json")));
            await canvas.RefreshAsync();
            Assert.Equal(["City", "Company", "Person", "Project"], canvas.Palette.Select(t => t.Name).Order());

            Assert.True(await canvas.OpenViewAsync(IoPath.Combine(folder, DemoDataset.ViewName)), canvas.Status);
            Assert.Equal(15, canvas.Nodes.Count);
            Assert.Equal(21, canvas.Edges.Count);

            var types = new SchemaEditorViewModel(new SchemaEditor(store, DemoDataset.Namespace));
            await types.RefreshAsync();
            Assert.Equal(4, types.EntityTypes.Count);
            Assert.Equal(5, types.LinkTypes.Count);

            var search = new SearchBuilderViewModel(store, DemoDataset.Namespace);
            search.AddEntity().EntityType = "Person";
            search.Entities[0].AddCondition().Attribute = "role";
            search.Entities[0].Conditions[0].Value = "Engineer";
            search.AddEntity().EntityType = "Company";
            search.AddLink().LinkType = "worksFor";
            Assert.True(await search.SearchAsync(), search.Status);
            Assert.Equal(2, search.Networks.Count);
            Assert.NotNull(search.Graph);

            var reports = new ReportViewModel(store, canvas);
            canvas.Select(canvas.Nodes.Single(n => n.Label == "Nova Energy"));
            Assert.True(await reports.RunAsync(ReportKind.Owns), reports.Status);
            Assert.Contains("Smart grid", reports.Rows.Select(r => r.Label));
            canvas.Select(canvas.Nodes.Single(n => n.Label == "Robot arm"));
            Assert.True(await reports.RunAsync(ReportKind.OwnedBy));
            Assert.Contains("Ada Byron", reports.Rows.Select(r => r.Label));
            Assert.DoesNotContain("Robot arm", reports.Rows.Select(r => r.Label));

            var console = new EqlConsole(store, DemoDataset.Namespace);
            var outcome = (await console.RunAsync("SELECT name FROM Person WHERE age > 40;")).Single();
            Assert.Equal(EqlOutcomeKind.Table, outcome.Kind);
            Assert.Contains("3", outcome.Message, StringComparison.Ordinal);

            var graph = new GraphExplorer([.. search.Networks.Select(n => n.Result)]);
            Assert.True(graph.TotalEntities >= 3);
            Assert.True(canvas.ExportSvg(IoPath.Combine(folder, "c.svg")), canvas.Status);
            Assert.True(await canvas.ExportTriplesAsync(IoPath.Combine(folder, "c.nt")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task A_plain_query_on_a_file_connection_to_the_demo_answers_with_rows()
    {
        var folder = Copy();
        try
        {
            var profile = ConnectionProfile.ForFile("Demo", IoPath.Combine(folder, DemoDataset.FileName), DemoDataset.Namespace);
            using var session = new ConnectionFactory(new InMemoryCredentialStore(), null, fileQueriesSeeNamedGraphs: true).Open(profile);

            var result = await new QueryWorkbench(session.Connector).RunAsync("SELECT * WHERE { ?s ?p ?o } LIMIT 3");

            Assert.Equal(WorkbenchResultKind.Table, result.Kind);
            Assert.Equal(3, result.Rows.Count);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_demo_button_copies_the_files_once_and_keeps_edits()
    {
        var folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-demo2-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var shell = new ShellViewModel(new InMemoryCredentialStore(), new ConnectionFactory(new InMemoryCredentialStore(), null), null)
            {
                Recents = new RecentFiles(IoPath.Combine(folder, "recent.json")),
            };
            shell.New();

            Assert.True(shell.UseDemo(Samples(), IoPath.Combine(folder, "demo")), shell.Status);

            Assert.Equal("Demo", shell.Name);
            Assert.Equal(DemoDataset.Namespace, shell.AriadneNamespace);
            Assert.True(File.Exists(IoPath.Combine(folder, "demo", DemoDataset.FileName)));
            Assert.Single(shell.Recents.Items);

            File.WriteAllText(IoPath.Combine(folder, "demo", DemoDataset.FileName), "# edited\n");
            Assert.True(shell.UseDemo(Samples(), IoPath.Combine(folder, "demo")));
            Assert.Equal("# edited\n", File.ReadAllText(IoPath.Combine(folder, "demo", DemoDataset.FileName)));

            Assert.False(shell.UseDemo(IoPath.Combine(folder, "nowhere"), IoPath.Combine(folder, "other")));
            Assert.StartsWith("Error:", shell.Status, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
