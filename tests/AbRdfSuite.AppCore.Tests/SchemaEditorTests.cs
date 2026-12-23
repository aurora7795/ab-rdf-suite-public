using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class SchemaEditorTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector store = new();

    public void Dispose() => store.Dispose();

    private SchemaEditor Open() => new(store, Ns);

    private static AttributeDraft New(string name, string type) => new(string.Empty, name, type);

    [Fact]
    public async Task An_entity_type_is_created_listed_with_its_attributes_and_deleted()
    {
        var editor = Open();

        await editor.CreateEntityTypeAsync("Person", string.Empty, [New("name", "string"), New("born", "dateTime")]);
        await editor.CreateEntityTypeAsync("Employee", "Person", [New("salary", "decimal")]);

        var snapshot = await editor.LoadAsync();
        Assert.Equal(["Employee", "Person"], snapshot.EntityTypes.Select(t => t.Name));
        var person = snapshot.EntityTypes.Single(t => t.Name == "Person");
        Assert.Equal(string.Empty, person.Parent);
        Assert.Equal(["born:dateTime", "name:string"], person.Attributes.Select(a => $"{a.Name}:{a.DataType}").Order(StringComparer.Ordinal));
        Assert.Equal("Person", snapshot.EntityTypes.Single(t => t.Name == "Employee").Parent);

        await editor.DeleteEntityTypeAsync(snapshot.EntityTypes.Single(t => t.Name == "Employee"));
        Assert.Equal(["Person"], (await editor.LoadAsync()).EntityTypes.Select(t => t.Name));
    }

    [Fact]
    public async Task Editing_renames_adds_removes_retypes_and_renames_attributes()
    {
        var editor = Open();
        await editor.CreateEntityTypeAsync("Person", string.Empty, [New("name", "string"), New("age", "integer"), New("nick", "string")]);
        var original = (await editor.LoadAsync()).EntityTypes.Single();

        await editor.AlterEntityTypeAsync(original, "Human",
        [
            new AttributeDraft("name", "fullName", "string"),
            new AttributeDraft("age", "age", "decimal"),
            New("email", "string"),
        ]);

        var after = (await editor.LoadAsync()).EntityTypes.Single();
        Assert.Equal("Human", after.Name);
        Assert.Equal(["age:decimal", "email:string", "fullName:string"], after.Attributes.Select(a => $"{a.Name}:{a.DataType}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_link_type_is_created_changed_and_deleted()
    {
        var editor = Open();
        await editor.CreateEntityTypeAsync("Person", string.Empty, []);
        await editor.CreateEntityTypeAsync("Company", string.Empty, []);
        await editor.CreateLinkTypeAsync("worksFor", isDirectional: true, ["Person"], ["Company"]);

        var created = (await editor.LoadAsync()).LinkTypes.Single();
        Assert.True(created.IsDirectional);
        Assert.Equal(["Person"], created.Domains);
        Assert.Equal(["Company"], created.Ranges);

        await editor.AlterLinkTypeAsync(created, "employedBy", isDirectional: false, ["Person", "Company"], ["Company"]);

        var changed = (await editor.LoadAsync()).LinkTypes.Single();
        Assert.Equal("employedBy", changed.Name);
        Assert.False(changed.IsDirectional);
        Assert.Equal(["Company", "Person"], changed.Domains.Order(StringComparer.Ordinal));

        await editor.DeleteLinkTypeAsync(changed);
        Assert.Empty((await editor.LoadAsync()).LinkTypes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1st")]
    [InlineData("has space")]
    [InlineData("under_score")]
    public async Task Names_that_the_eql_grammar_cannot_use_are_rejected(string name)
    {
        await Assert.ThrowsAsync<FormatException>(() => Open().CreateEntityTypeAsync(name, string.Empty, []));
    }

    [Fact]
    public async Task Duplicate_attributes_and_unknown_data_types_are_rejected_before_anything_is_written()
    {
        var editor = Open();
        await Assert.ThrowsAsync<FormatException>(() => editor.CreateEntityTypeAsync("T", string.Empty, [New("a", "string"), New("A", "string")]));
        await Assert.ThrowsAsync<FormatException>(() => editor.CreateEntityTypeAsync("T", string.Empty, [New("a", "blob")]));
        Assert.Empty((await editor.LoadAsync()).EntityTypes);
    }

    [Fact]
    public async Task Creating_a_type_that_exists_reports_the_store_message()
    {
        var editor = Open();
        await editor.CreateEntityTypeAsync("Person", string.Empty, []);
        var error = await Assert.ThrowsAsync<AriadneGeneralException>(() => editor.CreateEntityTypeAsync("Person", string.Empty, []));
        Assert.Contains("already exists", error.Message, StringComparison.Ordinal);
    }
}

public sealed class SchemaEditorViewModelTests : IDisposable
{
    private readonly InMemoryStoreConnector store = new();

    public void Dispose() => store.Dispose();

    [Fact]
    public async Task Saving_a_new_type_lists_it_selects_it_and_editing_changes_it()
    {
        var model = new SchemaEditorViewModel(new SchemaEditor(store, "http://example.org/ont#"));
        await model.RefreshAsync();
        model.NewEntityType();
        model.EntityName = "Person";
        model.AddAttribute();
        model.Attributes[0].Name = "name";

        await model.SaveEntityTypeAsync();

        Assert.Equal("Saved Person.", model.Status);
        Assert.Equal("Person", model.SelectedEntityType?.Name);
        Assert.Equal(["name"], model.Attributes.Select(a => a.Name));

        model.Attributes[0].DataType = "integer";
        model.AddAttribute();
        model.Attributes[1].Name = "email";
        await model.SaveEntityTypeAsync();
        Assert.Equal(["email:string", "name:integer"], model.SelectedEntityType!.Attributes.Select(a => $"{a.Name}:{a.DataType}").Order(StringComparer.Ordinal));

        model.RemoveAttribute(model.Attributes[1]);
        await model.SaveEntityTypeAsync();
        Assert.Single(model.SelectedEntityType!.Attributes);
    }

    [Fact]
    public async Task Errors_are_shown_in_the_status_and_nothing_is_created()
    {
        var model = new SchemaEditorViewModel(new SchemaEditor(store, "http://example.org/ont#"));
        model.EntityName = "1bad";

        await model.SaveEntityTypeAsync();

        Assert.StartsWith("Error: A name must start with a letter", model.Status, StringComparison.Ordinal);
        Assert.Empty(model.EntityTypes);
    }

    [Fact]
    public async Task Link_types_are_saved_from_comma_separated_names_and_deleted()
    {
        var model = new SchemaEditorViewModel(new SchemaEditor(store, "http://example.org/ont#"));
        model.EntityName = "Person";
        await model.SaveEntityTypeAsync();
        model.NewLinkType();
        model.LinkName = "knows";
        model.LinkDomains = "Person";
        model.LinkRanges = "Person, Person";

        await model.SaveLinkTypeAsync();

        Assert.Equal("knows", model.SelectedLinkType?.Name);
        Assert.Equal(["Person"], model.SelectedLinkType!.Ranges);

        await model.DeleteLinkTypeAsync();
        Assert.Empty(model.LinkTypes);
        Assert.Equal("Deleted knows.", model.Status);
    }

    [Fact]
    public async Task Link_type_pickers_list_the_entity_types_follow_the_ticks_and_flag_a_type_that_no_longer_exists()
    {
        var model = new SchemaEditorViewModel(new SchemaEditor(store, "http://example.org/ont#"));
        model.EntityName = "Person";
        await model.SaveEntityTypeAsync();
        model.NewEntityType();
        model.EntityName = "Company";
        await model.SaveEntityTypeAsync();
        model.NewLinkType();

        Assert.Equal(["Company", "Person"], model.DomainChoices.Select(c => c.Name).Order());
        Assert.Equal("Any type", model.DomainSummary);

        model.DomainChoices.Single(c => c.Name == "Person").IsSelected = true;
        model.RangeChoices.Single(c => c.Name == "Company").IsSelected = true;
        model.RangeChoices.Single(c => c.Name == "Person").IsSelected = true;
        Assert.Equal("Person", model.LinkDomains);
        Assert.Equal(2, Split(model.LinkRanges).Length);

        model.LinkDomains = "Person, Gone";
        var gone = model.DomainChoices.Single(c => c.Name == "Gone");
        Assert.True(gone.IsMissing);
        Assert.True(gone.IsSelected);
        Assert.Equal("Gone (no longer exists)", gone.Display);

        gone.IsSelected = false;
        Assert.Equal("Person", model.LinkDomains);
    }

    private static string[] Split(string text) => text.Split(", ");
}
