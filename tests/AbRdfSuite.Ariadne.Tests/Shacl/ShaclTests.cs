using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Shacl;
using AbRdfSuite.Ariadne.Transfer;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Shacl;

public sealed class ShaclTests
{
    private const string Ns = "http://example.org/shapes#";

    private static async Task<LocalStoreConnector> StoreWithPersonAsync()
    {
        var store = new LocalStoreConnector();
        var session = new AriadneSession(store, new EqlTranslator(), defaultNamespace: Ns);
        await session.ExecuteEqlAsync("CREATE ENTITY_TYPE Person (name STRING, age INTEGER);");
        return store;
    }

    private static string Person(string age) => $"""
        @prefix : <{Ns}> .
        @prefix xsd: <http://www.w3.org/2001/XMLSchema#> .
        :ann a :Person ; :name "Ann" ; :age {age} .
        """;

    [Fact]
    public async Task Shapes_are_generated_from_the_entity_types_and_their_attributes()
    {
        using var store = await StoreWithPersonAsync();
        var turtle = ShaclService.ToTurtle(await new ShaclService(store).GenerateShapesAsync());
        Assert.Contains("targetClass", turtle);
        Assert.Contains(Ns + "Person", turtle.Replace("<", string.Empty).Replace(">", string.Empty));
        Assert.Contains("datatype", turtle);
        Assert.Contains("integer", turtle);
    }

    [Fact]
    public async Task Data_that_matches_the_types_conforms()
    {
        using var store = await StoreWithPersonAsync();
        var report = await new ShaclService(store).ValidateDocumentAsync(Person("30"), RdfFormat.Turtle);
        Assert.True(report.Conforms, report.Text);
    }

    [Fact]
    public async Task Data_with_the_wrong_datatype_is_reported_in_readable_words()
    {
        using var store = await StoreWithPersonAsync();
        var report = await new ShaclService(store).ValidateDocumentAsync(Person("\"thirty\""), RdfFormat.Turtle);
        Assert.False(report.Conforms);
        var problem = Assert.Single(report.Problems);
        Assert.EndsWith("ann", problem.Focus);
        Assert.EndsWith("age", problem.Path);
        Assert.Contains("age", problem.Message);
    }

    [Fact]
    public async Task An_import_with_validation_on_refuses_bad_data_and_writes_nothing()
    {
        using var store = await StoreWithPersonAsync();
        var transfer = new RdfTransfer(store) { ValidateAgainstSchema = true };
        var error = await Assert.ThrowsAsync<ShaclValidationException>(() => transfer.ImportAsync(Person("\"thirty\""), RdfFormat.Turtle));
        Assert.False(error.Report.Conforms);
        Assert.Contains("age", error.Message);
        Assert.DoesNotContain("Ann", await new RdfTransfer(store).ExportGraphAsync(RdfFormat.Turtle));

        Assert.Equal(3, await transfer.ImportAsync(Person("30"), RdfFormat.Turtle));
    }

    [Fact]
    public async Task An_import_with_validation_off_accepts_anything()
    {
        using var store = await StoreWithPersonAsync();
        Assert.Equal(3, await new RdfTransfer(store).ImportAsync(Person("\"thirty\""), RdfFormat.Turtle));
    }
}
