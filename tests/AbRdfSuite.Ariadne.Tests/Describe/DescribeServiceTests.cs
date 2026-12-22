using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Describe;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Describe;

public sealed class DescribeServiceTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector _store = new();
    private readonly DescribeService _describe;

    public DescribeServiceTests()
    {
        _describe = new DescribeService(_store);
    }

    public void Dispose() => _store.Dispose();

    private async Task SeedAsync()
    {
        var ddl = new DdlService(_store);
        var person = new AriadneEntityType(Ns, "Person") { EntityLabel = "A person" };
        person.EntAttributes.Add(new AriadneAttributeType { AttributeName = "name", DataType = "string" });
        person.EntAttributes.Add(new AriadneAttributeType { AttributeName = "age", DataType = "integer", AttributeLabel = "Age in years" });
        await ddl.EntityTypes.AddAsync(person);
        await ddl.EntityTypes.AddAsync(new AriadneEntityType(Ns, "Employee") { IsSubclassOf = "Person" });
        var knows = new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeName = "knows", IsUniDirectional = true };
        knows.Domains.Add(new SemanticUri(Ns, "Person"));
        knows.Ranges.Add(new SemanticUri(Ns, "Employee"));
        await ddl.LinkTypes.AddAsync(knows);
    }

    [Fact]
    public async Task AttributeType_DescribesLabelDataTypeAndDomains()
    {
        await SeedAsync();

        var type = await _describe.GetAttributeTypeAsync(Ns, "age");

        Assert.Equal("Age in years", type.AttributeLabel);
        Assert.Equal("integer", type.DataType);
        Assert.Equal(new SemanticUri(Ns, "Person"), Assert.Single(type.Domains));
        Assert.Equal(
            "<DescribeAttributeResult><Namespace>http://example.org/ont#</Namespace><AttributeName>age</AttributeName><DataType>integer</DataType><IsUsedBy><EntityType>http://example.org/ont#Person</EntityType></IsUsedBy></DescribeAttributeResult>",
            DescribeXml.AttributeType(type).ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
    }

    [Fact]
    public async Task EntityType_DescribesAttributesParentAndChildren()
    {
        await SeedAsync();

        var person = await _describe.GetEntityTypeAsync(Ns, "Person");
        var children = await _describe.GetChildEntityTypesAsync(Ns, "Person");

        Assert.Equal("A person", person.EntityLabel);
        Assert.Equal("Thing", person.IsSubclassOf);
        Assert.Equal(["age", "name"], person.EntAttributes.Select(a => a.AttributeName));
        Assert.Equal(["Employee"], children);
        Assert.Equal(
            "<EntityDefinition><DescribeEntityTypeResult><Namespace>http://example.org/ont#</Namespace><EntityName>Person</EntityName>"
            + "<EntityAttributes><EntityAttribute namespace=\"http://example.org/ont#\" name=\"age\" dataType=\"integer\" />"
            + "<EntityAttribute namespace=\"http://example.org/ont#\" name=\"name\" dataType=\"string\" /></EntityAttributes>"
            + "<Parent>Thing</Parent><Children><Child>Employee</Child></Children></DescribeEntityTypeResult></EntityDefinition>",
            DescribeXml.EntityType(person, children).ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
    }

    [Fact]
    public async Task EntityType_WithoutChildrenOmitsTheChildrenElement()
    {
        await SeedAsync();

        var employee = await _describe.GetEntityTypeAsync(Ns, "Employee");
        var xml = DescribeXml.EntityType(employee, await _describe.GetChildEntityTypesAsync(Ns, "Employee"));

        Assert.Equal("Person", employee.IsSubclassOf);
        Assert.DoesNotContain("Children", xml.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task LinkType_DescribesDirectionalityDomainsAndRanges()
    {
        await SeedAsync();

        var type = await _describe.GetLinkTypeAsync(Ns, "knows");

        Assert.True(type.IsUniDirectional);
        Assert.Equal(
            "<LinkDefinition><DescribeLinkTypeResult><Namespace>http://example.org/ont#</Namespace><LinkDescription>knows</LinkDescription>"
            + "<Directionality>NonDirectional</Directionality><Ranges><Range>http://example.org/ont#Employee</Range></Ranges>"
            + "<Domains><Domain>http://example.org/ont#Person</Domain></Domains></DescribeLinkTypeResult></LinkDefinition>",
            DescribeXml.LinkType(type).ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
    }

    [Fact]
    public async Task Lists_ReturnEveryTypeSorted()
    {
        await SeedAsync();

        var entityTypes = await _describe.ListEntityTypesAsync();
        var linkTypes = await _describe.ListLinkTypesAsync();

        Assert.Equal(
            "<EntityDefinition><EntityType>http://example.org/ont#Employee</EntityType><EntityType>http://example.org/ont#Person</EntityType></EntityDefinition>",
            DescribeXml.EntityTypeList(entityTypes).ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
        Assert.Equal(
            "<LinkDefinition><LinkType>http://example.org/ont#knows</LinkType></LinkDefinition>",
            DescribeXml.LinkTypeList(linkTypes).ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
    }

    [Fact]
    public async Task MissingTypesThrowRecordMissing()
    {
        await Assert.ThrowsAsync<AriadneRecordMissingException>(() => _describe.GetAttributeTypeAsync(Ns, "nope"));
        await Assert.ThrowsAsync<AriadneRecordMissingException>(() => _describe.GetEntityTypeAsync(Ns, "nope"));
        await Assert.ThrowsAsync<AriadneRecordMissingException>(() => _describe.GetLinkTypeAsync(Ns, "nope"));
    }
}
