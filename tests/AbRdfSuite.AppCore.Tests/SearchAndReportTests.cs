using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class SearchAndReportTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector store = new();

    public void Dispose() => store.Dispose();

    // Ann (40) knows Bob (12); Ann works for Acme; Acme owns Fleet (a Vehicle).
    private async Task<EntityCanvasViewModel> SeedAsync()
    {
        var editor = new SchemaEditor(store, Ns);
        await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string"), new AttributeDraft(string.Empty, "age", "integer")]);
        await editor.CreateEntityTypeAsync("Company", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
        await editor.CreateEntityTypeAsync("Vehicle", string.Empty, [new AttributeDraft(string.Empty, "make", "string")]);
        await editor.CreateLinkTypeAsync("knows", false, ["Person"], ["Person"]);
        await editor.CreateLinkTypeAsync("worksFor", true, ["Person"], ["Company"]);
        await editor.CreateLinkTypeAsync("owns", true, ["Company"], ["Vehicle"]);
        var canvas = new EntityCanvasViewModel(store, Ns);
        await canvas.RefreshAsync();
        async Task Add(string type, params (string Name, string Value)[] values)
        {
            var form = new EntityFormViewModel(canvas.Palette.Single(t => t.Name == type));
            foreach (var (name, value) in values)
            {
                form.Fields.Single(f => f.Name == name).Text = value;
            }

            Assert.True(await canvas.AddEntityAsync(form), canvas.Status);
        }

        await Add("Person", ("name", "Ann"), ("age", "40"));
        await Add("Person", ("name", "Bob"), ("age", "12"));
        await Add("Company", ("name", "Acme"));
        await Add("Vehicle", ("make", "Fleet"));
        async Task Link(int from, int to, string type) =>
            Assert.True(await canvas.LinkAsync(canvas.Nodes[from], canvas.Nodes[to], canvas.LinkTypes.Single(l => l.Name == type)), canvas.Status);
        await Link(0, 1, "knows");
        await Link(0, 2, "worksFor");
        await Link(2, 3, "owns");
        return canvas;
    }

    private SearchBuilderViewModel Builder(Func<IReadOnlyList<Ariadne.NetworkSearch.NetworkSearchResult>, Task<string>>? add = null) => new(store, Ns, add);

    [Fact]
    public async Task A_store_timeout_in_the_search_tab_is_reported_not_thrown()
    {
        var builder = new SearchBuilderViewModel(new TimingOutQueries(), Ns);

        await builder.RefreshAsync();
        Assert.Equal("Error: the store did not answer in time.", builder.Status);

        builder.AddEntity().EntityType = "Person";
        builder.IsTable = true;
        Assert.False(await builder.SearchAsync());
        Assert.Equal("Error: the store did not answer in time.", builder.Status);

        builder.IsTable = false;
        Assert.False(await builder.SearchAsync());
        Assert.Equal("Error: the store did not answer in time.", builder.Status);
    }

    private sealed class TimingOutQueries : AbRdfSuite.Ariadne.Connectors.IStoreConnector
    {
        public Uri? DefaultGraph => null;

        public Task<AbRdfSuite.Ariadne.Connectors.QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) =>
            Task.FromException<AbRdfSuite.Ariadne.Connectors.QueryResult>(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) =>
            Task.FromException(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));
    }

    [Fact]
    public async Task A_form_search_finds_the_networks_and_says_the_same_in_eql()
    {
        await SeedAsync();
        var builder = Builder();
        await builder.RefreshAsync();
        Assert.Equal(["*", "Company", "Person", "Vehicle"], builder.EntityTypes);
        var person = builder.AddEntity();
        person.EntityType = "Person";
        person.AddCondition().Attribute = "age";
        person.Conditions[0].Comparison = ">";
        person.Conditions[0].Value = "18";
        var company = builder.AddEntity();
        company.EntityType = "Company";
        var link = builder.AddLink();
        link.LinkType = "worksFor";

        Assert.True(await builder.SearchAsync(), builder.Status);

        Assert.Equal("1 network(s) found.", builder.Status);
        Assert.Equal("Ann, Acme", builder.Networks.Single().Summary.Replace("Ann, Acme", "Ann, Acme"));
        Assert.Equal(2, builder.Graph!.Drawing.Nodes.Count);
        Assert.Equal("SELECT NETWORK IN http://example.org/ont# FROM Person a, Company b WHERE a.age > 18 LINKFROM DIRECTIONAL_LINK a TO b = worksFor;", builder.Eql);

        // The EQL is real: running it in the console finds the same single network.
        var console = new EqlConsole(store, Ns);
        var outcome = (await console.RunAsync(builder.Eql)).Single();
        Assert.Equal(EqlOutcomeKind.Table, outcome.Kind);
        Assert.Equal("1 network(s).", outcome.Message);
    }

    [Fact]
    public async Task Elastic_and_non_directional_links_and_not_conditions_are_written_and_run()
    {
        await SeedAsync();
        var builder = Builder();
        var a = builder.AddEntity();
        a.EntityType = "Person";
        a.AddCondition().Attribute = "name";
        a.Conditions[0].Value = "Ann";
        var b = builder.AddEntity();
        b.EntityType = "Vehicle";
        var link = builder.AddLink();
        link.Kind = SearchLinkRow.Elastic;
        link.Hops = 3;

        Assert.True(await builder.SearchAsync(), builder.Status);

        Assert.Equal("SELECT NETWORK IN http://example.org/ont# FROM Person a, Vehicle b WHERE a.name = 'Ann' LINKFROM ELASTIC_LINK a TO b WITHIN 3 HOPS;", builder.Eql);
        Assert.NotEmpty(builder.Networks);
        Assert.Contains(builder.Networks, n => n.Summary.Contains("Fleet", StringComparison.Ordinal));
        builder.Links[0].Kind = SearchLinkRow.NonDirectional;
        Assert.Contains("NON_DIRECTIONAL_LINK a TO b = *", builder.ToEql(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Picking_one_network_draws_only_it_and_adding_puts_the_networks_on_the_canvas()
    {
        var canvas = await SeedAsync();
        canvas.Clear();
        var builder = Builder(canvas.AddNetworksAsync);
        builder.AddEntity().EntityType = "Person";
        builder.AddEntity().EntityType = "Person";
        builder.AddLink().LinkType = "knows";
        await builder.SearchAsync();
        Assert.NotEmpty(builder.Networks);
        var all = builder.Graph!.TotalEntities;

        builder.SelectedNetwork = builder.Networks[0];
        Assert.Equal(2, builder.Graph!.TotalEntities);
        Assert.True(all >= 2);

        Assert.True(await builder.AddToCanvasAsync());
        Assert.Equal(2, canvas.Nodes.Count);
        Assert.Single(canvas.Edges);
        Assert.StartsWith("Added 2 entities", builder.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_form_that_makes_no_sense_is_refused_with_a_message()
    {
        var builder = Builder();
        builder.AddEntity();
        builder.AddEntity();
        builder.AddLink().To = builder.Entities[0].Alias;
        builder.Links[0].From = builder.Entities[0].Alias;

        Assert.False(await builder.SearchAsync());
        Assert.Equal("Error: A link cannot start and end at a.", builder.Status);

        builder.RemoveLink(builder.Links[0]);
        builder.Entities[0].AddCondition();
        Assert.False(await builder.SearchAsync());
        Assert.Equal("Error: A condition on a has no attribute name.", builder.Status);

        builder.Entities[0].Conditions[0].Attribute = "name";
        builder.Entities[0].Conditions[0].Value = "O'Neil";
        Assert.Null(builder.ToEql());
        builder.RemoveEntity(builder.Entities[1]);
        Assert.Single(builder.Entities);
    }

    [Fact]
    public async Task Reports_list_what_an_entity_owns_and_who_owns_it_and_add_them_to_the_canvas()
    {
        var canvas = await SeedAsync();
        var reports = new ReportViewModel(store, canvas);
        canvas.Select(canvas.Nodes[2]);

        Assert.True(await reports.RunAsync(ReportKind.Owns), reports.Status);
        Assert.Equal(["Fleet"], reports.Rows.Select(r => r.Label));
        Assert.Equal("Owned by Acme", reports.Title);
        Assert.Equal(2, reports.Graph!.Drawing.Nodes.Count);

        canvas.Select(canvas.Nodes[3]);
        Assert.True(await reports.RunAsync(ReportKind.OwnedBy));
        Assert.Contains("Acme", reports.Rows.Select(r => r.Label));
        Assert.Contains("Ann", reports.Rows.Select(r => r.Label));

        canvas.Clear();
        Assert.True(await reports.AddToCanvasAsync());
        Assert.True(canvas.Nodes.Count >= 3);
        Assert.NotEmpty(canvas.Edges);

        canvas.Clear();
        Assert.False(await reports.RunAsync(ReportKind.Owns));
        Assert.Equal("Select an entity on the canvas first.", reports.Status);
    }

    [Fact]
    public async Task Reports_explain_themselves_say_when_nothing_is_found_and_follow_the_canvas_selection()
    {
        var canvas = await SeedAsync();
        var reports = new ReportViewModel(store, canvas);
        var changed = new List<string?>();
        reports.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.False(reports.CanRun);
        Assert.False(reports.CanAdd);
        Assert.Contains("What it owns", reports.Selection, StringComparison.Ordinal);

        canvas.Select(canvas.Nodes[3]);
        Assert.True(reports.CanRun);
        Assert.Equal("Selected on the canvas: " + canvas.Nodes[3].Label + " (" + canvas.Nodes[3].TypeName + ")", reports.Selection);
        Assert.Contains(nameof(ReportViewModel.Selection), changed);

        Assert.True(await reports.RunAsync(ReportKind.Owns));
        Assert.Equal("Nothing found: " + canvas.Nodes[3].Label + " owns nothing.", reports.Status);
        Assert.True(reports.CanAdd);

        canvas.Select(canvas.Nodes[2]);
        for (var i = 0; i < 200 && reports.Rows.Count == 0; i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(["Fleet"], reports.Rows.Select(r => r.Label));
        Assert.Equal("1 found.", reports.Status);
    }

    [Fact]
    public async Task A_label_made_from_a_name_follows_the_name_but_a_typed_label_does_not()
    {
        var canvas = await SeedAsync();
        var ann = canvas.Nodes[0];
        Assert.Equal("Ann", ann.Label);

        var form = new EntityFormViewModel(canvas.Palette.Single(t => t.Name == "Person"), ann);
        form.Fields.Single(f => f.Name == "name").Text = "Anna";
        Assert.True(await canvas.UpdateEntityAsync(form), canvas.Status);
        Assert.Equal("Anna", ann.Label);

        var typed = new EntityFormViewModel(canvas.Palette.Single(t => t.Name == "Person"), ann) { Label = "The boss" };
        Assert.True(await canvas.UpdateEntityAsync(typed));
        Assert.Equal("The boss", ann.Label);

        var again = new EntityFormViewModel(canvas.Palette.Single(t => t.Name == "Person"), ann);
        again.Fields.Single(f => f.Name == "name").Text = "Annabel";
        Assert.True(await canvas.UpdateEntityAsync(again));
        Assert.Equal("The boss", ann.Label);
    }

    [Fact]
    public async Task A_pattern_is_drawn_with_positions_joined_by_arrows_and_run_as_a_search()
    {
        await SeedAsync();
        var builder = Builder();
        var person = builder.AddEntityAt("Person", 100, 80);
        var company = builder.AddEntityAt("Company", 360, 80);
        var other = builder.AddEntityAt("Person", 100, 220);
        Assert.Equal(["a", "b", "c"], builder.Entities.Select(e => e.Alias));

        builder.RemoveEntity(company);
        Assert.Equal("b", builder.AddEntityAt("Company", 360, 80).Alias);

        var link = builder.Connect(person, builder.Entities.Single(e => e.EntityType == "Company"));
        Assert.NotNull(link);
        Assert.Same(link, builder.SelectedLink);
        Assert.Null(builder.SelectedEntity);
        Assert.Equal("any link", link!.Caption);
        link.LinkType = "worksFor";
        Assert.Equal("worksFor", link.Caption);
        link.Kind = SearchLinkRow.Elastic;
        link.Hops = 3;
        Assert.Equal("up to 3 links", link.Caption);
        link.Kind = SearchLinkRow.Directional;
        Assert.Null(builder.Connect(person, person));

        person.AddCondition().Attribute = "age";
        person.Conditions[0].Comparison = ">";
        person.Conditions[0].Value = "18";
        Assert.Equal(["a: Person", "age > 18"], person.Lines);
        Assert.Equal(["c: Person"], other.Lines);

        Assert.True(await builder.SearchAsync(), builder.Status);
        Assert.Equal("1 network(s) found.", builder.Status);
        Assert.Equal("SELECT NETWORK IN http://example.org/ont# FROM Person a, Person c, Company b WHERE a.age > 18 LINKFROM DIRECTIONAL_LINK a TO b = worksFor;", builder.Eql);

        builder.SelectedEntity = other;
        Assert.True(builder.RemoveSelected());
        Assert.DoesNotContain(other, builder.Entities);
        builder.SelectedLink = link;
        Assert.True(builder.RemoveSelected());
        Assert.Empty(builder.Links);
        Assert.False(builder.RemoveSelected());
    }

    [Fact]
    public async Task A_table_search_returns_the_rows_the_eql_console_returns_for_the_same_statement()
    {
        await SeedAsync();
        var builder = Builder();
        await builder.RefreshAsync();
        builder.IsTable = true;
        var person = builder.AddEntity();
        person.EntityType = "Person";
        person.AddCondition().Attribute = "age";
        person.Conditions[0].Comparison = ">";
        person.Conditions[0].Value = "18";

        Assert.True(await builder.SearchAsync(), builder.Status);

        Assert.Equal("SELECT * FROM Person WHERE age > 18;", builder.Eql);
        Assert.Equal("1 row(s) found.", builder.Status);
        var expected = (await new EqlConsole(store, Ns).RunAsync(builder.Eql)).Single();
        Assert.Equal(expected.Columns, builder.Table!.Columns);
        Assert.Equal(expected.Rows.Select(r => string.Join('|', r)), builder.Table.Rows.Select(r => string.Join('|', r)));
        Assert.Contains("Ann", builder.Table.Rows.Single());
    }

    [Theory]
    [InlineData("5", "5")]
    [InlineData("-5", "-5")]
    [InlineData("5.25", "5.25")]
    [InlineData("1,000", "'1,000'")]
    [InlineData("1,5", "'1,5'")]
    [InlineData(".5", "'.5'")]
    [InlineData("5.", "'5.'")]
    [InlineData("1e5", "'1e5'")]
    [InlineData("+5", "'+5'")]
    public void Only_a_plain_number_is_written_without_quotes_in_eql(string value, string written)
    {
        var builder = Builder();
        var person = builder.AddEntity();
        person.EntityType = "Person";
        person.AddCondition().Attribute = "age";
        person.Conditions[0].Value = value;

        Assert.Equal($"SELECT * FROM Person WHERE age = {written};", builder.ToTableEql());
        Assert.Contains($"{person.Alias}.age = {written}", builder.ToEql(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_table_search_needs_one_named_entity_and_no_links_and_reports_what_is_wrong()
    {
        await SeedAsync();
        var builder = Builder();
        builder.IsTable = true;
        Assert.False(await builder.SearchAsync());
        Assert.StartsWith("Error: ", builder.Status, StringComparison.Ordinal);

        var person = builder.AddEntity();
        person.EntityType = "*";
        Assert.Null(builder.ToTableEql());
        person.EntityType = "Person";
        person.AddCondition().Attribute = "name";
        person.Conditions[0].Value = "O'Neil";
        Assert.Null(builder.ToTableEql());
        person.Conditions[0].Value = "Ann";
        Assert.Equal("SELECT * FROM Person WHERE name = 'Ann';", builder.ToTableEql());
        builder.AddEntity().EntityType = "Company";
        Assert.Null(builder.ToTableEql());
    }

    [Fact]
    public async Task Chosen_table_rows_go_onto_the_canvas()
    {
        var canvas = await SeedAsync();
        canvas.Clear();
        var builder = Builder(canvas.AddNetworksAsync);
        builder.IsTable = true;
        builder.AddEntity().EntityType = "Person";
        Assert.False(await builder.AddRowsToCanvasAsync([]));
        Assert.True(await builder.SearchAsync(), builder.Status);
        Assert.Equal(2, builder.Table!.Rows.Count);

        Assert.False(await builder.AddRowsToCanvasAsync([]));
        var ann = builder.Table.Rows.Single(r => r.Contains("Ann"));
        Assert.True(await builder.AddRowsToCanvasAsync([ann]), builder.Status);

        Assert.Equal(["Ann"], canvas.Nodes.Select(n => n.Label));
    }
}
