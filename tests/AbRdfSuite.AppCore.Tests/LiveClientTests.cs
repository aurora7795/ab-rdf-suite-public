using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Live;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

/// <summary>A fact that runs against live stores: Docker containers or stores named by environment variables (see docs/backend.md).</summary>
public sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute()
    {
        if (!LiveClient.Available)
        {
            Skip = "No live store available. Start Docker, or set ABRDF_LIVE_FUSEKI and/or ABRDF_LIVE_OXIGRAPH.";
        }
    }
}

internal static class LiveClient
{
    public static bool Available =>
        StoreContainers.Enabled
        || Environment.GetEnvironmentVariable("ABRDF_LIVE_FUSEKI") is { Length: > 0 }
        || Environment.GetEnvironmentVariable("ABRDF_LIVE_OXIGRAPH") is { Length: > 0 };

    public static async Task<List<ConnectionProfile>> ProfilesAsync()
    {
        var profiles = new List<ConnectionProfile>();
        if (Environment.GetEnvironmentVariable("ABRDF_LIVE_FUSEKI") is { Length: > 0 } fuseki)
        {
            var root = fuseki.TrimEnd('/');
            profiles.Add(new ConnectionProfile("Fuseki", new Uri(root + "/sparql"), new Uri(root + "/update")));
        }
        else if (StoreContainers.Enabled)
        {
            var (query, update) = await StoreContainers.FusekiAsync();
            profiles.Add(new ConnectionProfile("Fuseki", query, update));
        }

        if (Environment.GetEnvironmentVariable("ABRDF_LIVE_OXIGRAPH") is { Length: > 0 } oxigraph)
        {
            var root = oxigraph.TrimEnd('/');
            profiles.Add(new ConnectionProfile("Oxigraph", new Uri(root + "/query"), new Uri(root + "/update")));
        }
        else if (StoreContainers.Enabled)
        {
            var (query, update) = await StoreContainers.OxigraphAsync();
            profiles.Add(new ConnectionProfile("Oxigraph", query, update));
        }

        return profiles;
    }
}

/// <summary>What the Morse and RobinSPARQL windows do, run against real stores without a display.</summary>
public sealed class LiveClientTests
{
    private readonly ConnectionFactory factory = new(new InMemoryCredentialStore());

    [LiveFact]
    public async Task Test_connection_succeeds_against_each_store()
    {
        foreach (var profile in await LiveClient.ProfilesAsync())
        {
            var result = await factory.TestAsync(profile);
            Assert.True(result.Succeeded, profile.Name + ": " + result.Message);
        }
    }

    [LiveFact]
    public async Task Test_connection_fails_cleanly_for_a_closed_port_and_a_wrong_path()
    {
        var live = (await LiveClient.ProfilesAsync())[0];
        var closed = await factory.TestAsync(live with { QueryEndpoint = new Uri(live.QueryEndpoint, "http://127.0.0.1:1/sparql") });
        Assert.False(closed.Succeeded);
        var wrongPath = await factory.TestAsync(live with { QueryEndpoint = new Uri(live.QueryEndpoint, "/no-such-dataset/sparql") });
        Assert.False(wrongPath.Succeeded);
        Assert.NotEmpty(wrongPath.Message);
    }

    [LiveFact]
    public async Task The_workbench_runs_updates_selects_and_asks_and_reports_errors()
    {
        foreach (var profile in await LiveClient.ProfilesAsync())
        {
            using var session = factory.Open(profile);
            var workbench = new QueryWorkbench(session.Connector);
            var graph = "urn:abrdf:live:" + Guid.NewGuid().ToString("N");
            try
            {
                var update = await workbench.RunAsync($"INSERT DATA {{ GRAPH <{graph}> {{ <urn:x> <urn:p> \"v1\", \"v,2\" }} }}");
                Assert.Equal(WorkbenchResultKind.Update, update.Kind);

                var table = await workbench.RunAsync($"SELECT ?o WHERE {{ GRAPH <{graph}> {{ <urn:x> <urn:p> ?o }} }}");
                Assert.Equal(WorkbenchResultKind.Table, table.Kind);
                Assert.Equal(["v,2", "v1"], table.Rows.Select(r => r[0]).Order(StringComparer.Ordinal));
                Assert.Contains("\"v,2\"", ResultExport.ToCsv(table), StringComparison.Ordinal);

                var ask = await workbench.RunAsync($"ASK {{ GRAPH <{graph}> {{ <urn:x> <urn:p> \"v1\" }} }}");
                Assert.Equal(WorkbenchResultKind.Boolean, ask.Kind);
                Assert.Equal("true", ask.Message);

                var bad = await workbench.RunAsync("SELEKT nonsense");
                Assert.Equal(WorkbenchResultKind.Error, bad.Kind);
            }
            finally
            {
                await workbench.RunAsync($"DROP SILENT GRAPH <{graph}>");
            }
        }
    }

    [LiveFact]
    public async Task The_eql_console_runs_the_supported_verbs_and_shows_the_generated_sparql()
    {
        foreach (var profile in await LiveClient.ProfilesAsync())
        {
            using var session = factory.Open(profile);
            var ns = $"http://live.example/{Guid.NewGuid():N}/";
            try
            {
                var console = new EqlConsole(session.Connector, ns);
                var outcomes = await console.RunAsync("""
                    CREATE ENTITY_TYPE Person (name STRING, age INTEGER);
                    CREATE DIRECTIONAL_LINK_TYPE parentOf LINKFROM Person, LINKTO Person;
                    ALTER ENTITY_TYPE Person ADDATTRIBUTES (email STRING);
                    CREATE ENTITY Person (name 'Ann', age 40);
                    CREATE ENTITY Person (name 'Bob', age 12);
                    SELECT name, age FROM Person WHERE age > 18;
                    SELECT name FROM Person WHERE name NOT = 'Ann';
                    DESCRIBE ENTITY_TYPE Person;
                    DESCRIBE LINK_TYPE parentOf;
                    LIST ALL_ENTITY_TYPES;
                    LIST ALL_LINK_TYPES;
                    """);

                Assert.All(outcomes, o => Assert.NotEqual(EqlOutcomeKind.Error, o.Kind));
                Assert.Equal(11, outcomes.Count);
                Assert.Equal(["Ann", "40"], outcomes[5].Rows.Single());
                Assert.Equal(["Bob"], outcomes[6].Rows.Single());
                Assert.Contains("email", outcomes[7].Message, StringComparison.Ordinal);
                Assert.All(outcomes.Take(5), o => Assert.NotEmpty(o.Sparql));
                Assert.Contains(outcomes[5].Sparql, q => q.Contains("SELECT", StringComparison.OrdinalIgnoreCase));

                var link = await console.RunAsync("DELETE LINK_TYPE parentOf;\nDELETE ENTITY_TYPE Person;");
                Assert.All(link, o => Assert.NotEqual(EqlOutcomeKind.Error, o.Kind));

                var bad = await console.RunAsync("CREATE ENTITY_TYPE Broken (x BLOB);");
                Assert.Equal(EqlOutcomeKind.Error, bad.Single().Kind);
                Assert.Equal(1, bad.Single().Diagnostic!.Line);
            }
            finally
            {
                await session.Connector.UpdateAsync($"DELETE {{ ?s ?p ?o }} WHERE {{ ?s ?p ?o . FILTER (STRSTARTS(STR(?s), \"{ns}\")) }}");
                await session.Connector.UpdateAsync($"DELETE {{ GRAPH ?g {{ ?s ?p ?o }} }} WHERE {{ GRAPH ?g {{ ?s ?p ?o }} FILTER (STRSTARTS(STR(?s), \"{ns}\") || STRSTARTS(STR(?g), \"{ns}\")) }}");
            }
        }
    }

    [LiveFact]
    public async Task The_schema_editor_creates_edits_and_deletes_types()
    {
        foreach (var profile in await LiveClient.ProfilesAsync())
        {
            using var session = factory.Open(profile);
            var ns = $"http://live.example/{Guid.NewGuid():N}/";
            var editor = new SchemaEditor(session.Connector, ns);
            try
            {
                await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
                await editor.CreateEntityTypeAsync("Company", string.Empty, []);
                await editor.CreateLinkTypeAsync("worksFor", true, ["Person"], ["Company"]);
                var loaded = await editor.LoadAsync();
                var person = loaded.EntityTypes.Single(t => t.Namespace == ns && t.Name == "Person");
                await editor.AlterEntityTypeAsync(person, "Human", [new AttributeDraft("name", "name", "string"), new AttributeDraft(string.Empty, "age", "integer")]);
                loaded = await editor.LoadAsync();
                Assert.Equal(["age", "name"], loaded.EntityTypes.Single(t => t.Namespace == ns && t.Name == "Human").Attributes.Select(a => a.Name).Order(StringComparer.Ordinal));
                await editor.DeleteLinkTypeAsync(loaded.LinkTypes.Single(l => l.Namespace == ns));
                foreach (var type in loaded.EntityTypes.Where(t => t.Namespace == ns))
                {
                    await editor.DeleteEntityTypeAsync(type);
                }

                Assert.DoesNotContain((await editor.LoadAsync()).EntityTypes, t => t.Namespace == ns);
            }
            finally
            {
                await session.Connector.UpdateAsync($"DELETE {{ ?s ?p ?o }} WHERE {{ ?s ?p ?o . FILTER (STRSTARTS(STR(?s), \"{ns}\")) }}");
                await session.Connector.UpdateAsync($"DELETE {{ GRAPH ?g {{ ?s ?p ?o }} }} WHERE {{ GRAPH ?g {{ ?s ?p ?o }} FILTER (STRSTARTS(STR(?s), \"{ns}\") || STRSTARTS(STR(?g), \"{ns}\")) }}");
            }
        }
    }

    [LiveFact]
    public async Task The_canvas_adds_links_expands_and_deletes_entities()
    {
        foreach (var profile in await LiveClient.ProfilesAsync())
        {
            using var session = factory.Open(profile);
            var ns = $"http://live.example/{Guid.NewGuid():N}/";
            try
            {
                var editor = new SchemaEditor(session.Connector, ns);
                await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string"), new AttributeDraft(string.Empty, "age", "integer")]);
                await editor.CreateLinkTypeAsync("knows", false, ["Person"], ["Person"]);
                var canvas = new EntityCanvasViewModel(session.Connector, ns);
                await canvas.RefreshAsync();
                foreach (var (name, age) in new[] { ("Ann", "40"), ("Bob", "12") })
                {
                    var form = new EntityFormViewModel(canvas.Palette.Single(t => t.Namespace == ns));
                    form.Fields.Single(f => f.Name == "name").Text = name;
                    form.Fields.Single(f => f.Name == "age").Text = age;
                    Assert.True(await canvas.AddEntityAsync(form), canvas.Status);
                }

                Assert.True(await canvas.LinkAsync(canvas.Nodes[0], canvas.Nodes[1], canvas.LinkTypes.Single(l => l.Namespace == ns)), canvas.Status);
                var ann = canvas.Nodes[0];
                canvas.Clear();
                Assert.True(await canvas.AddExistingAsync(ann.Namespace, ann.Uid), canvas.Status);
                Assert.True(await canvas.ExpandAsync(canvas.Nodes.Single()), canvas.Status);
                Assert.Equal(["Ann", "Bob"], canvas.Nodes.Select(n => n.Label).Order(StringComparer.Ordinal));
                Assert.Single(canvas.Edges);

                var edit = new EntityFormViewModel(canvas.Palette.Single(t => t.Namespace == ns), canvas.Nodes.Single(n => n.Label == "Bob"));
                edit.Fields.Single(f => f.Name == "age").Text = "13";
                Assert.True(await canvas.UpdateEntityAsync(edit), canvas.Status);
                canvas.Select(canvas.Nodes.Single(n => n.Label == "Bob"));
                Assert.True(await canvas.DeleteSelectedAsync(), canvas.Status);
                Assert.Empty(canvas.Edges);
            }
            finally
            {
                await session.Connector.UpdateAsync($"DELETE {{ ?s ?p ?o }} WHERE {{ ?s ?p ?o . FILTER (STRSTARTS(STR(?s), \"{ns}\")) }}");
                await session.Connector.UpdateAsync($"DELETE {{ GRAPH ?g {{ ?s ?p ?o }} }} WHERE {{ GRAPH ?g {{ ?s ?p ?o }} FILTER (STRSTARTS(STR(?s), \"{ns}\") || STRSTARTS(STR(?g), \"{ns}\")) }}");
            }
        }
    }
    [LiveFact]
    public async Task The_search_builder_and_reports_find_networks_on_each_store()
    {
        foreach (var profile in await LiveClient.ProfilesAsync())
        {
            using var session = factory.Open(profile);
            var ns = $"http://live.example/{Guid.NewGuid():N}/";
            try
            {
                var editor = new SchemaEditor(session.Connector, ns);
                await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string"), new AttributeDraft(string.Empty, "age", "integer")]);
                await editor.CreateEntityTypeAsync("Company", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
                await editor.CreateEntityTypeAsync("Vehicle", string.Empty, [new AttributeDraft(string.Empty, "make", "string")]);
                await editor.CreateLinkTypeAsync("worksFor", true, ["Person"], ["Company"]);
                await editor.CreateLinkTypeAsync("owns", true, ["Company"], ["Vehicle"]);
                var canvas = new EntityCanvasViewModel(session.Connector, ns);
                await canvas.RefreshAsync();
                async Task Add(string type, params (string Name, string Value)[] values)
                {
                    var form = new EntityFormViewModel(canvas.Palette.Single(t => t.Namespace == ns && t.Name == type));
                    foreach (var (name, value) in values)
                    {
                        form.Fields.Single(f => f.Name == name).Text = value;
                    }

                    Assert.True(await canvas.AddEntityAsync(form), canvas.Status);
                }

                await Add("Person", ("name", "Ann"), ("age", "40"));
                await Add("Company", ("name", "Acme"));
                await Add("Vehicle", ("make", "Fleet"));
                Assert.True(await canvas.LinkAsync(canvas.Nodes[0], canvas.Nodes[1], canvas.LinkTypes.Single(l => l.Namespace == ns && l.Name == "worksFor")), canvas.Status);
                Assert.True(await canvas.LinkAsync(canvas.Nodes[1], canvas.Nodes[2], canvas.LinkTypes.Single(l => l.Namespace == ns && l.Name == "owns")), canvas.Status);

                var builder = new SearchBuilderViewModel(session.Connector, ns);
                var person = builder.AddEntity();
                person.EntityType = "Person";
                person.AddCondition().Attribute = "age";
                person.Conditions[0].Comparison = ">";
                person.Conditions[0].Value = "18";
                builder.AddEntity().EntityType = "Company";
                builder.AddLink().LinkType = "worksFor";
                Assert.True(await builder.SearchAsync(), profile.Name + ": " + builder.Status);
                Assert.Equal("1 network(s) found.", builder.Status);

                var elastic = new SearchBuilderViewModel(session.Connector, ns);
                var start = elastic.AddEntity();
                start.EntityType = "Person";
                elastic.AddEntity().EntityType = "Vehicle";
                var link = elastic.AddLink();
                link.Kind = SearchLinkRow.Elastic;
                link.Hops = 3;
                Assert.True(await elastic.SearchAsync(), profile.Name + ": " + elastic.Status);
                Assert.Contains(elastic.Networks, n => n.Summary.Contains("Fleet", StringComparison.Ordinal));

                var reports = new ReportViewModel(session.Connector, canvas);
                canvas.Select(canvas.Nodes[1]);
                Assert.True(await reports.RunAsync(ReportKind.Owns), profile.Name + ": " + reports.Status);
                Assert.Equal(["Fleet"], reports.Rows.Select(r => r.Label));
            }
            finally
            {
                await session.Connector.UpdateAsync($"DELETE {{ ?s ?p ?o }} WHERE {{ ?s ?p ?o . FILTER (STRSTARTS(STR(?s), \"{ns}\")) }}");
                await session.Connector.UpdateAsync($"DELETE {{ GRAPH ?g {{ ?s ?p ?o }} }} WHERE {{ GRAPH ?g {{ ?s ?p ?o }} FILTER (STRSTARTS(STR(?s), \"{ns}\") || STRSTARTS(STR(?g), \"{ns}\")) }}");
            }
        }
    }
}
