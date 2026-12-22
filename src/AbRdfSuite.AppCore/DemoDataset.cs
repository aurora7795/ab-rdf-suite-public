using AbRdfSuite.Ariadne.Connectors;

namespace AbRdfSuite.AppCore;

/// <summary>
/// The sample data for demonstrations: a small company network that makes the canvas, graph, search and report tabs
/// show something. The committed copy is <c>samples/demo.nq</c> with <c>samples/demo.morseview.json</c>; this class makes
/// them, and a test keeps the committed files working.
/// </summary>
public static class DemoDataset
{
    /// <summary>The Ariadne namespace of the sample types and links.</summary>
    public const string Namespace = "http://example.org/demo#";

    /// <summary>The name of the sample data file.</summary>
    public const string FileName = "demo.nq";

    /// <summary>The name of the sample saved view.</summary>
    public const string ViewName = "demo.morseview.json";

    /// <summary>Creates the types, entities and links in a store, and lays them out on a canvas.</summary>
    /// <param name="connector">An empty store.</param>
    /// <returns>The canvas with everything on it, ready to save as a view.</returns>
    public static async Task<EntityCanvasViewModel> BuildAsync(IStoreConnector connector)
    {
        ArgumentNullException.ThrowIfNull(connector);
        var editor = new SchemaEditor(connector, Namespace);
        static AttributeDraft A(string name, string type = "string") => new(string.Empty, name, type);
        await editor.CreateEntityTypeAsync("Person", string.Empty, [A("name"), A("role"), A("age", "integer")]);
        await editor.CreateEntityTypeAsync("Company", string.Empty, [A("name"), A("sector"), A("founded", "integer")]);
        await editor.CreateEntityTypeAsync("Project", string.Empty, [A("name"), A("status"), A("budget", "integer")]);
        await editor.CreateEntityTypeAsync("City", string.Empty, [A("name"), A("country")]);
        await editor.CreateLinkTypeAsync("worksFor", true, ["Person"], ["Company"]);
        await editor.CreateLinkTypeAsync("manages", true, ["Person"], ["Project"]);
        await editor.CreateLinkTypeAsync("knows", false, ["Person"], ["Person"]);
        await editor.CreateLinkTypeAsync("locatedIn", true, ["Company"], ["City"]);
        await editor.CreateLinkTypeAsync("funds", true, ["Company"], ["Project"]);

        var canvas = new EntityCanvasViewModel(connector, Namespace);
        await canvas.RefreshAsync();
        var nodes = new Dictionary<string, CanvasNode>(StringComparer.Ordinal);

        async Task Add(string type, string key, params (string Field, string Value)[] values)
        {
            var form = new EntityFormViewModel(canvas.Palette.Single(t => t.Name == type));
            foreach (var (field, value) in values)
            {
                form.Fields.Single(f => f.Name == field).Text = value;
            }

            if (!await canvas.AddEntityAsync(form))
            {
                throw new InvalidOperationException(canvas.Status);
            }

            nodes[key] = canvas.Nodes[^1];
        }

        async Task Link(string from, string type, string to)
        {
            if (!await canvas.LinkAsync(nodes[from], nodes[to], canvas.LinkTypes.Single(l => l.Name == type)))
            {
                throw new InvalidOperationException(canvas.Status);
            }
        }

        await Add("City", "london", ("name", "London"), ("country", "United Kingdom"));
        await Add("City", "berlin", ("name", "Berlin"), ("country", "Germany"));
        await Add("City", "lisbon", ("name", "Lisbon"), ("country", "Portugal"));
        await Add("Company", "acme", ("name", "Acme Robotics"), ("sector", "Manufacturing"), ("founded", "1998"));
        await Add("Company", "nova", ("name", "Nova Energy"), ("sector", "Energy"), ("founded", "2009"));
        await Add("Company", "orbit", ("name", "Orbit Labs"), ("sector", "Software"), ("founded", "2016"));
        await Add("Project", "arm", ("name", "Robot arm"), ("status", "Active"), ("budget", "250000"));
        await Add("Project", "grid", ("name", "Smart grid"), ("status", "Planning"), ("budget", "900000"));
        await Add("Project", "vision", ("name", "Vision model"), ("status", "Active"), ("budget", "120000"));
        await Add("Person", "ada", ("name", "Ada Byron"), ("role", "Engineer"), ("age", "36"));
        await Add("Person", "grace", ("name", "Grace Hart"), ("role", "Director"), ("age", "52"));
        await Add("Person", "alan", ("name", "Alan Reed"), ("role", "Analyst"), ("age", "41"));
        await Add("Person", "katherine", ("name", "Katherine Lowe"), ("role", "Engineer"), ("age", "29"));
        await Add("Person", "linus", ("name", "Linus Ford"), ("role", "Manager"), ("age", "47"));
        await Add("Person", "mary", ("name", "Mary Shaw"), ("role", "Designer"), ("age", "33"));

        await Link("acme", "locatedIn", "berlin");
        await Link("nova", "locatedIn", "lisbon");
        await Link("orbit", "locatedIn", "london");
        await Link("acme", "funds", "arm");
        await Link("nova", "funds", "grid");
        await Link("orbit", "funds", "vision");
        await Link("nova", "funds", "vision");
        await Link("ada", "worksFor", "acme");
        await Link("katherine", "worksFor", "acme");
        await Link("grace", "worksFor", "nova");
        await Link("alan", "worksFor", "nova");
        await Link("linus", "worksFor", "orbit");
        await Link("mary", "worksFor", "orbit");
        await Link("ada", "manages", "arm");
        await Link("grace", "manages", "grid");
        await Link("linus", "manages", "vision");
        await Link("ada", "knows", "grace");
        await Link("grace", "knows", "linus");
        await Link("alan", "knows", "katherine");
        await Link("mary", "knows", "linus");
        await Link("katherine", "knows", "ada");

        canvas.Layout();
        return canvas;
    }
}
