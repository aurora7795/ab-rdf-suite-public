using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ui;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Xunit;

namespace AbRdfSuite.RobinSparql.Tests;

public sealed class TestApp : Application
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>One headless Avalonia session for all tests; the UI runs on its own thread, so each test dispatches into it.</summary>
public sealed class HeadlessFixture : IDisposable
{
    private readonly HeadlessUnitTestSession session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    /// <summary>Runs a test body on the UI thread and waits for all of it, so a failed assertion fails the test.</summary>
    /// <param name="test">The body.</param>
    /// <returns>A task that fails when the body fails.</returns>
    public Task Run(Func<Task> test) => session.Dispatch(
        async () =>
        {
            await test();
            return true;
        },
        CancellationToken.None);

    public void Dispose() => session.Dispose();
}

public sealed partial class WindowTests(HeadlessFixture ui) : IClassFixture<HeadlessFixture>
{
    [Fact]
    public Task Running_a_query_fills_the_grid_and_the_status_line() => ui.Run(async () =>
    {
        var store = new FixedStore(new QueryResult(["s", "n"], [
            new Dictionary<string, string?> { ["s"] = "http://example.org/a", ["n"] = "1" },
            new Dictionary<string, string?> { ["s"] = "http://example.org/b", ["n"] = "2" },
        ]));
        var window = new MainWindow(_ => new QueryWorkbench(store));
        window.Show();

        await window.RunAsync();

        var grid = window.FindControl<DataGrid>("ResultsGrid")!;
        Assert.Equal(["s", "n"], grid.Columns.Select(c => c.Header?.ToString()));
        Assert.Equal(2, ((IReadOnlyCollection<object>)grid.ItemsSource!).Count);
        Assert.StartsWith("2 row(s).", window.FindControl<TextBlock>("StatusText")!.Text, StringComparison.Ordinal);
        Assert.Contains("SELECT", store.LastQuery, StringComparison.Ordinal);
    });

    [Fact]
    public Task The_editor_highlights_sparql_from_the_ported_xshd() => ui.Run(() =>
    {
        var window = new MainWindow(_ => new QueryWorkbench(new FixedStore(QueryResult.Empty)));
        window.Show();

        var editor = window.FindControl<AvaloniaEdit.TextEditor>("Editor")!;
        Assert.NotNull(editor.SyntaxHighlighting);
        Assert.Contains("Sparql", editor.SyntaxHighlighting!.Name, StringComparison.OrdinalIgnoreCase);
        return Task.CompletedTask;
    });

    [Fact]
    public Task An_error_is_shown_without_a_dialog_and_the_grid_is_cleared() => ui.Run(async () =>
    {
        var window = new MainWindow(_ => new QueryWorkbench(new FixedStore(new StoreException("endpoint down"))));
        window.Show();

        await window.RunAsync();

        Assert.Equal("Error: endpoint down", window.FindControl<TextBlock>("StatusText")!.Text);
        Assert.Empty(window.FindControl<DataGrid>("ResultsGrid")!.Columns);
    });

    [Fact]
    public Task Every_ported_highlighting_loads_including_the_ones_that_import_others() => ui.Run(() =>
    {
        var window = new MainWindow(_ => new QueryWorkbench(new FixedStore(QueryResult.Empty)));
        window.Show();
        foreach (var name in MainWindow.SyntaxNames)
        {
            var definition = AvaloniaEdit.Highlighting.HighlightingManager.Instance.GetDefinition(name);
            Assert.NotNull(definition);
            Assert.NotNull(definition.MainRuleSet);
        }

        return Task.CompletedTask;
    });

    [Fact]
    public Task Choosing_a_syntax_changes_the_editor_highlighting() => ui.Run(() =>
    {
        var window = new MainWindow(_ => new QueryWorkbench(new FixedStore(QueryResult.Empty)));
        window.Show();
        var editor = window.FindControl<AvaloniaEdit.TextEditor>("Editor")!;

        window.FindControl<ComboBox>("SyntaxBox")!.SelectedItem = "Turtle";

        Assert.Equal("Turtle", editor.SyntaxHighlighting!.Name);
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_connection_can_be_saved_picked_and_deleted_and_survives_a_restart() => ui.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "abrdf-ui-" + Guid.NewGuid().ToString("N"), "workspace.json");
        try
        {
            var store = new WorkspaceStore(path);
            var window = new MainWindow(_ => new QueryWorkbench(new FixedStore(QueryResult.Empty)), store);
            window.Show();
            var profiles = window.FindControl<ComboBox>("ProfileBox")!;
            window.FindControl<TextBox>("NameBox")!.Text = "Oxigraph";
            window.FindControl<TextBox>("EndpointBox")!.Text = "http://localhost:7878/query";
            window.FindControl<TextBox>("UpdateEndpointBox")!.Text = "http://localhost:7878/update";

            window.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

            Assert.Equal(2, profiles.ItemCount);
            Assert.Equal("Oxigraph", ((ConnectionProfile)profiles.SelectedItem!).Name);

            var restarted = new MainWindow(_ => new QueryWorkbench(new FixedStore(QueryResult.Empty)), store);
            restarted.Show();
            Assert.Equal(2, restarted.FindControl<ComboBox>("ProfileBox")!.ItemCount);

            profiles.SelectedIndex = 0;
            Assert.Equal("http://localhost:3030/ds/sparql", window.FindControl<TextBox>("EndpointBox")!.Text);

            profiles.SelectedItem = ((IEnumerable<ConnectionProfile>)profiles.ItemsSource!).First(p => p.Name == "Oxigraph");
            var answer = false;
            var question = string.Empty;
            window.DialogRunner = dialog =>
            {
                question = ((ConfirmDialog)dialog).Question;
                return Task.FromResult(answer);
            };
            window.FindControl<Button>("DeleteButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(2, profiles.ItemCount);
            Assert.StartsWith("Delete the connection Oxigraph?", question, StringComparison.Ordinal);

            answer = true;
            window.FindControl<Button>("DeleteButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1, profiles.ItemCount);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }

        return Task.CompletedTask;
    });

    [Fact]
    public Task Cancel_is_enabled_only_while_running_and_a_table_enables_copy_as_csv() => ui.Run(async () =>
    {
        var store = new FixedStore(new QueryResult(["x"], [new Dictionary<string, string?> { ["x"] = "1" }]));
        var window = new MainWindow(_ => new QueryWorkbench(store));
        window.Show();
        var cancel = window.FindControl<Button>("CancelButton")!;
        var copy = window.FindControl<Button>("CopyCsvButton")!;
        Assert.False(cancel.IsEnabled);
        Assert.False(copy.IsEnabled);

        await window.RunAsync();

        Assert.False(cancel.IsEnabled);
        Assert.True(copy.IsEnabled);
    });

    [Fact]
    public Task Two_tabs_on_two_stores_run_side_by_side_and_each_keeps_its_text_and_result() => ui.Run(async () =>
    {
        var path = Path.Combine(Path.GetTempPath(), "abrdf-ui-" + Guid.NewGuid().ToString("N"));
        try
        {
            var fuseki = new FixedStore(new QueryResult(["x"], [new Dictionary<string, string?> { ["x"] = "fuseki" }]));
            var oxigraph = new FixedStore(new QueryResult(["x"], [new Dictionary<string, string?> { ["x"] = "oxigraph" }]));
            var workspace = new WorkspaceStore(Path.Combine(path, "workspace.json"));
            var tabs = new TabsStore(Path.Combine(path, "tabs.json"));
            workspace.Save(new Workspace([ConnectionProfile.LocalFuseki, new ConnectionProfile("Oxigraph", new Uri("http://localhost:7878/query"))], []));
            QueryWorkbench Make(ConnectionProfile p) => new(p.Name == "Oxigraph" ? oxigraph : fuseki);
            var window = new MainWindow(Make, workspace, tabs);
            window.Show();
            var editor = window.FindControl<AvaloniaEdit.TextEditor>("Editor")!;
            var headers = window.FindControl<TabStrip>("TabHeaders")!;
            var grid = window.FindControl<DataGrid>("ResultsGrid")!;

            editor.Text = "SELECT ?x { first }";
            await window.RunAsync();
            window.FindControl<ListBox>("ConnectionList")!.SelectedItem = ((IEnumerable<ConnectionProfile>)window.FindControl<ListBox>("ConnectionList")!.ItemsSource!).Last();
            window.FindControl<Button>("NewEditorButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

            Assert.Equal(2, headers.ItemCount);
            Assert.Equal(AbRdfSuite.AppCore.EditorTabViewModel.DefaultText, editor.Text);
            Assert.Empty(grid.Columns);
            editor.Text = "SELECT ?x { second }";
            await window.RunAsync();
            Assert.Contains("SELECT ?x { second }", oxigraph.LastQuery, StringComparison.Ordinal);
            Assert.Contains("SELECT ?x { first }", fuseki.LastQuery, StringComparison.Ordinal);

            headers.SelectedIndex = 0;
            Assert.Equal("SELECT ?x { first }", editor.Text);
            Assert.Equal("fuseki", ((IReadOnlyList<IReadOnlyList<string>>)grid.ItemsSource!)[0][0]);
            Assert.Equal(ConnectionProfile.LocalFuseki, window.FindControl<ComboBox>("ProfileBox")!.SelectedItem);

            headers.SelectedIndex = 1;
            Assert.Equal("oxigraph", ((IReadOnlyList<IReadOnlyList<string>>)grid.ItemsSource!)[0][0]);

            window.Close();
            var restarted = new MainWindow(Make, workspace, tabs);
            restarted.Show();
            Assert.Equal(2, restarted.FindControl<TabStrip>("TabHeaders")!.ItemCount);
            Assert.Equal("SELECT ?x { second }", restarted.FindControl<AvaloniaEdit.TextEditor>("Editor")!.Text);
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    });

    [Fact]
    public Task Closing_a_tab_through_its_button_keeps_the_last_one() => ui.Run(() =>
    {
        var window = new MainWindow(_ => new QueryWorkbench(new FixedStore(QueryResult.Empty)));
        window.Show();
        window.FindControl<Button>("NewEditorButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        var headers = window.FindControl<TabStrip>("TabHeaders")!;
        Assert.Equal(2, headers.ItemCount);

        foreach (var close in window.GetVisualDescendants().OfType<Button>().Where(b => Equals(b.Content, "×")).ToList())
        {
            close.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        }

        Assert.Equal(1, headers.ItemCount);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Import_and_Export_RDF_move_a_file_through_the_store_of_the_tab() => ui.Run(async () =>
    {
        using var local = new LocalStoreConnector();
        var window = new MainWindow(_ => new QueryWorkbench(local));
        window.Show();
        var status = window.FindControl<TextBlock>("StatusText")!;
        var folder = Directory.CreateTempSubdirectory("robin-rdf-").FullName;
        try
        {
            var input = Path.Combine(folder, "in.ttl");
            await File.WriteAllTextAsync(input, "<http://example.org/s> <http://example.org/p> \"one\" .");
            window.FindControl<TextBox>("GraphBox")!.Text = "http://example.org/g";
            await window.ImportRdfFileAsync(input);
            Assert.Equal("Imported 1 triple from in.ttl into http://example.org/g.", status.Text);
            Assert.Single((await local.QueryAsync("SELECT ?o WHERE { GRAPH <http://example.org/g> { ?s ?p ?o } }")).Rows);

            var output = Path.Combine(folder, "out.nq");
            await window.ExportRdfFileAsync(output);
            Assert.Equal("Exported the data to out.nq.", status.Text);
            Assert.Contains("one", await File.ReadAllTextAsync(output), StringComparison.Ordinal);

            var bad = Path.Combine(folder, "bad.ttl");
            await File.WriteAllTextAsync(bad, "<http://example.org/s> <http://example.org/p> \"oops .");
            await window.ImportRdfFileAsync(bad);
            Assert.StartsWith("Error: Could not read bad.ttl", status.Text, StringComparison.Ordinal);
            Assert.Single((await local.QueryAsync("SELECT ?o WHERE { GRAPH ?g { ?s ?p ?o } }")).Rows);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public Task Exporting_a_result_to_a_file_that_cannot_be_written_says_so_and_RobinSPARQL_keeps_running() => ui.Run(async () =>
    {
        using var local = new LocalStoreConnector();
        await local.UpdateAsync("INSERT DATA { <http://example.org/a> <http://example.org/knows> <http://example.org/b> }");
        var window = new MainWindow(_ => new QueryWorkbench(local));
        window.Show();
        window.FindControl<AvaloniaEdit.TextEditor>("Editor")!.Text = "SELECT * WHERE { ?s ?p ?o }";
        await window.RunAsync();
        var status = window.FindControl<TextBlock>("StatusText")!;

        await window.SaveExportAsync(() => throw new UnauthorizedAccessException("Access to the path is denied."));
        Assert.Equal("Could not export: Access to the path is denied.", status.Text);

        var missing = Path.Combine(Path.GetTempPath(), "abrdf-missing-" + Guid.NewGuid().ToString("N"), "out.csv");
        await window.SaveExportAsync(() => Task.FromResult<Stream>(new FileStream(missing, FileMode.Create)));
        Assert.StartsWith("Could not export: ", status.Text, StringComparison.Ordinal);

        await window.RunAsync();
        Assert.StartsWith("1 row", status.Text, StringComparison.Ordinal);
    });

    [Fact]
    public Task A_construct_result_can_be_viewed_as_turtle_rdf_xml_and_rdf_json_and_exported() => ui.Run(async () =>
    {
        using var local = new LocalStoreConnector();
        await local.UpdateAsync("INSERT DATA { <http://example.org/a> <http://example.org/knows> <http://example.org/b> }");
        var window = new MainWindow(_ => new QueryWorkbench(local));
        window.Show();
        window.FindControl<AvaloniaEdit.TextEditor>("Editor")!.Text = "CONSTRUCT { ?s ?p ?o } WHERE { ?s ?p ?o }";
        var tabs = window.FindControl<TabStrip>("ResultTabs")!;
        var text = window.FindControl<AvaloniaEdit.TextEditor>("ResultText")!;
        var grid = window.FindControl<DataGrid>("ResultsGrid")!;

        await window.RunAsync();

        Assert.Equal(["Grid", "Turtle", "RDF/XML", "RDF/JSON", "N-Triples", "HTML"], tabs.Items.OfType<AbRdfSuite.AppCore.ResultView>().Select(v => v.Name));
        Assert.True(grid.IsVisible);
        Assert.Equal(["subject", "predicate", "object"], grid.Columns.Select(c => c.Header?.ToString()));
        Assert.StartsWith("1 triple(s).", window.FindControl<TextBlock>("StatusText")!.Text, StringComparison.Ordinal);

        foreach (var (name, expected, highlighting) in new[] { ("Turtle", "<http://example.org/b>", "Turtle"), ("RDF/XML", "rdf:RDF", "RdfXml"), ("RDF/JSON", "http://example.org/knows", "RdfJson") })
        {
            tabs.SelectedItem = tabs.Items.OfType<AbRdfSuite.AppCore.ResultView>().Single(v => v.Name == name);
            Assert.True(text.IsVisible);
            Assert.False(grid.IsVisible);
            Assert.Contains(expected, text.Text, StringComparison.Ordinal);
            Assert.Equal(highlighting, text.SyntaxHighlighting!.Name);
        }

        using var file = new MemoryStream();
        await window.ExportAsync(file);
        Assert.Contains("http://example.org/knows", System.Text.Encoding.UTF8.GetString(file.ToArray()), StringComparison.Ordinal);
        Assert.True(window.FindControl<Button>("ExportButton")!.IsEnabled);
    });

    [Fact]
    public Task The_chosen_result_view_is_kept_for_the_next_result_and_an_error_hides_the_tabs() => ui.Run(async () =>
    {
        var window = new MainWindow(_ => new QueryWorkbench(new FixedStore(new QueryResult(["x"], [new Dictionary<string, string?> { ["x"] = "1" }]))));
        window.Show();
        var tabs = window.FindControl<TabStrip>("ResultTabs")!;
        await window.RunAsync();
        tabs.SelectedItem = tabs.Items.OfType<AbRdfSuite.AppCore.ResultView>().Single(v => v.Name == "CSV");

        await window.RunAsync();

        Assert.Equal("CSV", ((AbRdfSuite.AppCore.ResultView)tabs.SelectedItem!).Name);
        Assert.Equal("x\r\n1\r\n", window.FindControl<AvaloniaEdit.TextEditor>("ResultText")!.Text);

        var failing = new MainWindow(_ => new QueryWorkbench(new FixedStore(new StoreException("down"))));
        failing.Show();
        await failing.RunAsync();
        Assert.False(failing.FindControl<TabStrip>("ResultTabs")!.IsVisible);
        Assert.False(failing.FindControl<Button>("ExportButton")!.IsEnabled);
    });

    [Fact]
    public Task The_comment_buttons_and_shortcut_change_the_selected_lines_and_undo_restores_them() => ui.Run(() =>
    {
        var window = new MainWindow(_ => new QueryWorkbench(new FixedStore(QueryResult.Empty)));
        window.Show();
        var editor = window.FindControl<AvaloniaEdit.TextEditor>("Editor")!;
        editor.Text = "SELECT *\nWHERE { ?s ?p ?o }";
        editor.Select(0, editor.Text.Length);

        window.FindControl<Button>("CommentButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("# SELECT *\n# WHERE { ?s ?p ?o }", editor.Text);

        window.FindControl<Button>("UncommentButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("SELECT *\nWHERE { ?s ?p ?o }", editor.Text);

        window.ChangeComment(comment: null);
        Assert.StartsWith("# SELECT", editor.Text, StringComparison.Ordinal);
        editor.Undo();
        Assert.Equal("SELECT *\nWHERE { ?s ?p ?o }", editor.Text);

        window.FindControl<ComboBox>("SyntaxBox")!.SelectedItem = "RdfJson";
        window.ChangeComment(comment: true);
        Assert.Equal("RDF/JSON has no comments.", window.FindControl<TextBlock>("StatusText")!.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Completion_offers_the_variables_of_the_query_and_inserts_the_chosen_one() => ui.Run(() =>
    {
        var window = new MainWindow(_ => new QueryWorkbench(new FixedStore(QueryResult.Empty)));
        window.Show();
        var editor = window.FindControl<AvaloniaEdit.TextEditor>("Editor")!;
        editor.Text = "SELECT ?name ?age { ?s ?p ?name FILTER(?";
        editor.CaretOffset = editor.Text.Length;

        var popup = window.ShowCompletion(force: false);

        Assert.NotNull(popup);
        var items = popup!.CompletionList.CompletionData;
        Assert.Equal(["?name", "?age", "?s", "?p"], items.Select(i => i.Text));
        items[1].Complete(editor.TextArea, new AvaloniaEdit.Document.AnchorSegment(editor.Document, editor.Text.Length - 1, 1), EventArgs.Empty);
        Assert.EndsWith("FILTER(?age", editor.Text, StringComparison.Ordinal);
        popup.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_connection_with_a_user_name_keeps_its_password_in_the_credential_store_and_signs_in() => ui.Run(async () =>
    {
        var handler = new AuthHandler();
        var credentials = new InMemoryCredentialStore();
        var pool = new WorkbenchPool(new ConnectionFactory(credentials, handler));
        var window = new MainWindow(pool.Get, credentials: credentials, pool: pool);
        window.Show();
        window.FindControl<TextBox>("NameBox")!.Text = "Secured";
        window.FindControl<TextBox>("EndpointBox")!.Text = "http://store.test/sparql";
        window.FindControl<TextBox>("UserBox")!.Text = "ada";
        window.FindControl<TextBox>("PasswordBox")!.Text = "s3cret";

        window.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await window.RunAsync();

        Assert.Equal("s3cret", credentials.GetSecret("robinsparql:Secured"));
        Assert.Equal(string.Empty, window.FindControl<TextBox>("PasswordBox")!.Text);
        Assert.Equal("ada", window.FindControl<TextBox>("UserBox")!.Text);
        Assert.Equal(Convert.ToBase64String("ada:s3cret"u8.ToArray()), handler.Parameter);
        window.Close();
    });

    [Fact]
    public Task The_history_window_finds_a_run_by_text_and_reopens_it_in_the_editor() => ui.Run(async () =>
    {
        var window = new MainWindow(_ => new QueryWorkbench(new FixedStore(QueryResult.Empty)));
        window.Show();
        var editor = window.FindControl<AvaloniaEdit.TextEditor>("Editor")!;
        editor.Text = "SELECT ?needle { ?s ?p ?needle }";
        await window.RunAsync();
        editor.Text = "SELECT ?hay { ?s ?p ?hay }";
        await window.RunAsync();

        var history = window.ShowHistory();
        var list = history.List;
        Assert.Equal(2, ((IReadOnlyCollection<object>)list.ItemsSource!).Count);
        history.Search.Text = "needle";
        var found = Assert.IsType<RunRecord>(Assert.Single((IEnumerable<object>)list.ItemsSource!));
        Assert.Equal("Local Fuseki", found.Connection);

        list.SelectedItem = found;
        Assert.Equal(found.Text, history.Preview.Text);
        history.OpenSelected();

        Assert.Equal("SELECT ?needle { ?s ?p ?needle }", editor.Text);
        history.DeleteSelected();
        Assert.Empty((IEnumerable<object>)list.ItemsSource!);
        history.Close();
        window.Close();
    });

    [Fact]
    public Task A_query_file_opens_into_the_editor_with_its_syntax_and_the_editor_text_saves_back() => ui.Run(async () =>
    {
        var folder = Path.Combine(Path.GetTempPath(), "abrdf-files-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var update = Path.Combine(folder, "load.ru");
            await File.WriteAllTextAsync(update, "INSERT DATA { <urn:a> <urn:b> <urn:c> }");
            var window = new MainWindow(_ => new QueryWorkbench(new FixedStore(QueryResult.Empty)));
            window.Show();
            var editor = window.FindControl<AvaloniaEdit.TextEditor>("Editor")!;

            await window.OpenQueryFileAsync(update);

            Assert.Equal("INSERT DATA { <urn:a> <urn:b> <urn:c> }", editor.Text);
            Assert.Equal("SparqlUpdate11", window.FindControl<ComboBox>("SyntaxBox")!.SelectedItem);
            editor.Text = "SELECT * { ?s ?p ?o }";
            var saved = Path.Combine(folder, "out.rq");
            await window.SaveQueryFileAsync(saved);
            Assert.Equal("SELECT * { ?s ?p ?o }", await File.ReadAllTextAsync(saved));

            await window.OpenQueryFileAsync(Path.Combine(folder, "missing.rq"));
            Assert.StartsWith("Could not open", window.FindControl<TextBlock>("StatusText")!.Text, StringComparison.Ordinal);
            Assert.Equal("SELECT * { ?s ?p ?o }", editor.Text);
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    private sealed class AuthHandler : HttpMessageHandler
    {
        public string? Parameter { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Parameter = request.Headers.Authorization?.Parameter;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("{\"head\":{\"vars\":[\"s\"]},\"results\":{\"bindings\":[]}}", System.Text.Encoding.UTF8, "application/sparql-results+json"),
            });
        }
    }

    [Theory]
    [InlineData("SparqlQuery11", "SPARQL 1.1 query")]
    [InlineData("SparqlUpdate11", "SPARQL 1.1 update")]
    [InlineData("RdfXml", "RDF/XML")]
    [InlineData("Turtle", "Turtle")]
    public void Syntax_names_are_readable(string name, string label) =>
        Assert.Equal(label, SyntaxLabels.Label.Convert(name, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Takes a picture of the window in both themes when <c>ABRDF_SHOTS</c> names a folder, so the look can be checked by eye.</summary>
    /// <returns>A task that completes when the pictures are taken.</returns>
    [Fact]
    public Task The_window_is_photographed_in_both_themes_on_request() => ui.Run(async () =>
    {
        var target = Environment.GetEnvironmentVariable("ABRDF_SHOTS");
        if (string.IsNullOrEmpty(target) && !AbRdfSuite.Support.GoldenImage.Active)
        {
            return;
        }

        foreach (var dark in (bool[])[true, false])
        {
            Application.Current!.RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
            var store = new FixedStore(new QueryResult(["person", "name", "age"], [
                new Dictionary<string, string?> { ["person"] = "http://example.org/ada", ["name"] = "Ada Byron", ["age"] = "36" },
                new Dictionary<string, string?> { ["person"] = "http://example.org/grace", ["name"] = "Grace Hart", ["age"] = "45" },
            ]));
            var window = new MainWindow(_ => new QueryWorkbench(store)) { Width = 1100, Height = 760 };
            window.Show();
            window.FindControl<AvaloniaEdit.TextEditor>("Editor")!.Text = "# People\nPREFIX ex: <http://example.org/>\nSELECT ?person ?name ?age\nWHERE { ?person ex:name ?name ; ex:age ?age . FILTER (?age > 30) }\nLIMIT 10";
            await window.RunAsync();
            await Task.Delay(150);
            var frame = window.CaptureRenderedFrame();
            if (!string.IsNullOrEmpty(target))
            {
                Directory.CreateDirectory(target);
                frame?.Save(Path.Combine(target, (dark ? "dark" : "light") + "-robin.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }

            AbRdfSuite.Support.GoldenImage.Check(frame, (dark ? "dark" : "light") + "-robinsparql");
            window.Close();
        }
    });

    private sealed class FixedStore : IStoreConnector
    {
        private readonly QueryResult? result;
        private readonly Exception? failure;

        public FixedStore(QueryResult result) => this.result = result;

        public FixedStore(Exception failure) => this.failure = failure;

        public Uri? DefaultGraph => null;

        public string LastQuery { get; private set; } = string.Empty;

        public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default)
        {
            LastQuery = sparqlQuery;
            return failure is null ? Task.FromResult(result!) : Task.FromException<QueryResult>(failure);
        }

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
