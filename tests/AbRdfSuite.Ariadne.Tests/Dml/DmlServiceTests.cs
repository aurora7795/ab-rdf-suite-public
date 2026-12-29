using AbRdfSuite.Ariadne.Dml;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Dml;

public sealed class DmlServiceTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";
    private const string Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#type";
    private const string Graph = "http://example.org/";

    private readonly InMemoryStoreConnector _store = new();
    private readonly DmlService _dml;
    private int _uidCounter;

    public DmlServiceTests()
    {
        _dml = new DmlService(_store, newUid: () => "e" + ++_uidCounter);
    }

    public void Dispose() => _store.Dispose();

    private async Task SeedSchemaAsync()
    {
        var person = new AriadneEntityType(Ns, "Person");
        person.EntAttributes.Add(new AriadneAttributeType { AttributeName = "age", DataType = "integer" });
        person.EntAttributes.Add(new AriadneAttributeType { AttributeName = "name", DataType = "string" });
        await _dml.Schema.EntityTypes.AddAsync(person);
        await _dml.Schema.EntityTypes.AddAsync(new AriadneEntityType(Ns, "Place"));
        var knows = new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeName = "knows" };
        knows.Domains.Add(new SemanticUri(Ns, "Person"));
        knows.Ranges.Add(new SemanticUri(Ns, "Person"));
        await _dml.Schema.LinkTypes.AddAsync(knows);
        var near = new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeName = "near", IsUniDirectional = true };
        near.Domains.Add(new SemanticUri(Ns, "Place"));
        near.Ranges.Add(new SemanticUri(Ns, "Place"));
        await _dml.Schema.LinkTypes.AddAsync(near);
    }

    private static AriadneEntity NewPerson(string name, string age)
    {
        var person = new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Person", EntityLabel = name };
        person.Attributes.Add(new AriadneEntityAttribute(Ns, "name", name));
        person.Attributes.Add(new AriadneEntityAttribute(Ns, "age", age));
        return person;
    }

    [Fact]
    public async Task AddEntity_StoresTypeLabelAndTypedAttributesInOneUpdate()
    {
        await SeedSchemaAsync();
        var updatesBefore = _store.Updates.Count;

        var uid = await _dml.Entities.AddAsync(NewPerson("Alice", "30"));

        Assert.Equal("e1", uid);
        Assert.Equal(updatesBefore + 1, _store.Updates.Count);
        Assert.Equal(Graph, _store.GraphOf(Ns + "e1", Rdf, Ns + "Person"));
        var age = await _dml.Attributes.GetAsync(Ns, "e1", "age");
        Assert.Equal("30", age.Value);
        Assert.Equal("integer", age.DataType);
        Assert.Contains("^^<http://www.w3.org/2001/XMLSchema#integer>", _store.Updates[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddEntity_LeavesOutAnEmptyValueOfATypedAttributeButKeepsAnEmptyString()
    {
        await SeedSchemaAsync();

        var uid = await _dml.Entities.AddAsync(NewPerson(string.Empty, string.Empty));

        Assert.DoesNotContain("integer", _store.Updates[^1].Replace("<http://www.w3.org/2001/XMLSchema#integer>", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("\"\"^^", _store.Updates[^1], StringComparison.Ordinal);
        var entity = await _dml.Entities.GetByIdAsync(Ns, uid);
        Assert.DoesNotContain(entity.Attributes, a => a.AttributeName == "age");
        Assert.Contains(entity.Attributes, a => a.AttributeName == "name" && a.Value == string.Empty);
    }

    [Fact]
    public async Task AddEntity_UnknownTypeThrowsAndWritesNothing()
    {
        await SeedSchemaAsync();
        var before = _store.TripleCount;

        await Assert.ThrowsAsync<AriadneRecordMissingException>(() =>
            _dml.Entities.AddAsync(new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Nope" }));

        Assert.Equal(before, _store.TripleCount);
    }

    [Fact]
    public async Task AddEntity_AttributeOutsideTheTypeDomainThrowsDomainRange()
    {
        await SeedSchemaAsync();
        var place = new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Place" };
        place.Attributes.Add(new AriadneEntityAttribute(Ns, "age", "3"));
        var before = _store.TripleCount;

        var ex = await Assert.ThrowsAsync<AriadneDomainRangeException>(() => _dml.Entities.AddAsync(place));

        Assert.Equal(Ns + "age", ex.AttributeOfException);
        Assert.Equal(before, _store.TripleCount);
    }

    [Fact]
    public async Task AddEntity_ValueWithQuoteCannotInjectSparql()
    {
        await SeedSchemaAsync();
        var person = NewPerson("x\" } ; DROP ALL ; INSERT DATA { <urn:a> <urn:b> \"", "1");

        var uid = await _dml.Entities.AddAsync(person);

        Assert.Equal("x\" } ; DROP ALL ; INSERT DATA { <urn:a> <urn:b> \"", (await _dml.Attributes.GetAsync(Ns, uid, "name")).Value);
        Assert.True(await _dml.Entities.ExistsAsync(Ns, uid));
    }

    [Fact]
    public async Task GetById_ReturnsTypeLabelAndAttributes()
    {
        await SeedSchemaAsync();
        var uid = await _dml.Entities.AddAsync(NewPerson("Alice", "30"));

        var entity = await _dml.Entities.GetByIdAsync(Ns, uid);

        Assert.Equal("Person", entity.EntityTypeName);
        Assert.Equal("Alice", entity.EntityLabel);
        Assert.Equal(["age", "name"], entity.Attributes.Select(a => a.AttributeName).Order(StringComparer.Ordinal));
        Assert.Equal("Person", await _dml.Entities.GetTypeNameAsync(Ns, uid));
    }

    [Fact]
    public async Task GetById_MissingEntityThrows()
    {
        await Assert.ThrowsAsync<AriadneRecordMissingException>(() => _dml.Entities.GetByIdAsync(Ns, "nope"));
    }

    [Fact]
    public async Task SetAttribute_ReplacesTheExistingValue()
    {
        await SeedSchemaAsync();
        var uid = await _dml.Entities.AddAsync(NewPerson("Alice", "30"));

        await _dml.Attributes.SetAsync(Ns, uid, new AriadneEntityAttribute(Ns, "age", "31"));

        Assert.Equal("31", (await _dml.Attributes.GetAsync(Ns, uid, "age")).Value);
        var all = await _store.QueryAsync($"SELECT ?v WHERE {{ GRAPH ?g {{ <{Ns}{uid}> <{Ns}age> ?v }} }}");
        Assert.Single(all.Rows);
    }

    [Fact]
    public async Task SetAttribute_ErrorsForMissingEntityAttributeTypeAndDomain()
    {
        await SeedSchemaAsync();
        var place = await _dml.Entities.AddAsync(new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Place" });

        await Assert.ThrowsAsync<AriadneRecordMissingException>(() => _dml.Attributes.SetAsync(Ns, "nope", new AriadneEntityAttribute(Ns, "age", "1")));
        await Assert.ThrowsAsync<AriadneRecordMissingException>(() => _dml.Attributes.SetAsync(Ns, place, new AriadneEntityAttribute(Ns, "height", "1")));
        await Assert.ThrowsAsync<AriadneDomainRangeException>(() => _dml.Attributes.SetAsync(Ns, place, new AriadneEntityAttribute(Ns, "age", "1")));
    }

    [Fact]
    public async Task DeleteAttribute_RemovesOnlyThatAttribute()
    {
        await SeedSchemaAsync();
        var uid = await _dml.Entities.AddAsync(NewPerson("Alice", "30"));

        await _dml.Attributes.DeleteAsync(Ns, uid, "age");

        Assert.False(await _dml.Attributes.HasAsync(Ns, uid, Ns, "age"));
        Assert.True(await _dml.Attributes.HasAsync(Ns, uid, Ns, "name"));
        await Assert.ThrowsAsync<AriadneRecordMissingException>(() => _dml.Attributes.GetAsync(Ns, uid, "age"));
    }

    [Fact]
    public async Task AddLabel_FailsWhenAlreadyLabelledButSetLabelReplaces()
    {
        await SeedSchemaAsync();
        var unlabelled = await _dml.Entities.AddAsync(new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Person" });

        await _dml.Attributes.AddLabelAsync(Ns, unlabelled, "First");
        await Assert.ThrowsAsync<AriadneGeneralException>(() => _dml.Attributes.AddLabelAsync(Ns, unlabelled, "Second"));
        await _dml.Attributes.SetLabelAsync(Ns, unlabelled, "Second");

        Assert.Equal("Second", (await _dml.Entities.GetByIdAsync(Ns, unlabelled)).EntityLabel);
    }

    [Fact]
    public async Task AddLink_StoresTheLinkAndListsItBothWays()
    {
        await SeedSchemaAsync();
        var a = await _dml.Entities.AddAsync(NewPerson("A", "1"));
        var b = await _dml.Entities.AddAsync(NewPerson("B", "2"));
        var link = new AriadneLink(Ns, a, Ns, b, Ns, "knows");

        await _dml.Links.AddAsync(link);

        Assert.True(await _dml.Links.ExistsAsync(link));
        Assert.Equal(Graph, _store.GraphOf(Ns + a, Ns + "knows", Ns + b));
        var from = Assert.Single(await _dml.Links.GetFromLinksAsync(Ns, a));
        Assert.Equal((a, b, "knows"), (from.FromUid, from.ToUid, from.LinkDescription));
        var to = Assert.Single(await _dml.Links.GetToLinksAsync(Ns, b));
        Assert.Equal((a, b, "knows"), (to.FromUid, to.ToUid, to.LinkDescription));
        Assert.Empty(await _dml.Links.GetFromLinksAsync(Ns, b));
    }

    [Fact]
    public async Task AddLink_TwiceThrowsDuplicateLinkWithTheLink()
    {
        await SeedSchemaAsync();
        var a = await _dml.Entities.AddAsync(NewPerson("A", "1"));
        var b = await _dml.Entities.AddAsync(NewPerson("B", "2"));
        await _dml.Links.AddAsync(new AriadneLink(Ns, a, Ns, b, Ns, "knows"));

        var duplicate = new AriadneLink(Ns, a, Ns, b, Ns, "knows");
        var ex = await Assert.ThrowsAsync<AriadneDuplicateLinkException>(() => _dml.Links.AddAsync(duplicate));

        Assert.Same(duplicate, ex.DuplicateLink);
        Assert.Contains(b, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddLink_OnASymmetricTypeCountsTheReverseDirectionAsDuplicate()
    {
        await SeedSchemaAsync();
        var a = await _dml.Entities.AddAsync(new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Place" });
        var b = await _dml.Entities.AddAsync(new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Place" });
        await _dml.Links.AddAsync(new AriadneLink(Ns, a, Ns, b, Ns, "near"));

        await Assert.ThrowsAsync<AriadneDuplicateLinkException>(() => _dml.Links.AddAsync(new AriadneLink(Ns, b, Ns, a, Ns, "near")));
    }

    [Fact]
    public async Task AddLink_OutsideDomainOrRangeThrowsDomainRange()
    {
        await SeedSchemaAsync();
        var person = await _dml.Entities.AddAsync(NewPerson("A", "1"));
        var place = await _dml.Entities.AddAsync(new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Place" });
        var before = _store.TripleCount;

        var ex = await Assert.ThrowsAsync<AriadneDomainRangeException>(() => _dml.Links.AddAsync(new AriadneLink(Ns, person, Ns, place, Ns, "knows")));

        Assert.Equal(Ns + "knows", ex.AttributeOfException);
        Assert.Equal(before, _store.TripleCount);
    }

    [Theory]
    [InlineData("missing-from")]
    [InlineData("missing-to")]
    [InlineData("missing-type")]
    public async Task AddLink_MissingPartThrowsRecordMissingNamingIt(string missing)
    {
        await SeedSchemaAsync();
        var a = await _dml.Entities.AddAsync(NewPerson("A", "1"));
        var b = await _dml.Entities.AddAsync(NewPerson("B", "2"));
        var link = missing switch
        {
            "missing-from" => new AriadneLink(Ns, "ghost", Ns, b, Ns, "knows"),
            "missing-to" => new AriadneLink(Ns, a, Ns, "ghost", Ns, "knows"),
            _ => new AriadneLink(Ns, a, Ns, b, Ns, "ghosts"),
        };

        var ex = await Assert.ThrowsAsync<AriadneRecordMissingException>(() => _dml.Links.AddAsync(link));

        Assert.Equal("addLink", ex.OperationFailed);
        Assert.Contains(missing == "missing-type" ? "ghosts" : "ghost", ex.ItemMissing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddLink_EntityNamespacesDefaultToTheLinkTypeNamespace()
    {
        await SeedSchemaAsync();
        var a = await _dml.Entities.AddAsync(NewPerson("A", "1"));
        var b = await _dml.Entities.AddAsync(NewPerson("B", "2"));

        await _dml.Links.AddAsync(new AriadneLink { NamespaceParam = Ns, LinkDescription = "knows", FromUid = a, ToUid = b });

        Assert.Equal(Graph, _store.GraphOf(Ns + a, Ns + "knows", Ns + b));
    }

    [Fact]
    public async Task DeleteLink_RemovesOnlyThatLink()
    {
        await SeedSchemaAsync();
        var a = await _dml.Entities.AddAsync(NewPerson("A", "1"));
        var b = await _dml.Entities.AddAsync(NewPerson("B", "2"));
        var c = await _dml.Entities.AddAsync(NewPerson("C", "3"));
        await _dml.Links.AddAsync(new AriadneLink(Ns, a, Ns, b, Ns, "knows"));
        await _dml.Links.AddAsync(new AriadneLink(Ns, a, Ns, c, Ns, "knows"));

        await _dml.Links.DeleteAsync(new AriadneLink(Ns, a, Ns, b, Ns, "knows"));

        Assert.False(await _dml.Links.ExistsAsync(new AriadneLink(Ns, a, Ns, b, Ns, "knows")));
        Assert.True(await _dml.Links.ExistsAsync(new AriadneLink(Ns, a, Ns, c, Ns, "knows")));
        await Assert.ThrowsAsync<AriadneRecordMissingException>(() => _dml.Links.DeleteAsync(new AriadneLink(Ns, a, Ns, "ghost", Ns, "knows")));
    }

    [Fact]
    public async Task DeleteEntity_RemovesItsLinksAndStatementsButNotOthers()
    {
        await SeedSchemaAsync();
        var a = await _dml.Entities.AddAsync(NewPerson("A", "1"));
        var b = await _dml.Entities.AddAsync(NewPerson("B", "2"));
        await _dml.Links.AddAsync(new AriadneLink(Ns, a, Ns, b, Ns, "knows"));

        Assert.True(await _dml.Entities.DeleteAsync(Ns, a));

        Assert.False(await _dml.Entities.ExistsAsync(Ns, a));
        Assert.True(await _dml.Entities.ExistsAsync(Ns, b));
        Assert.Empty(await _dml.Links.GetToLinksAsync(Ns, b));
        Assert.False(await _dml.Entities.DeleteAsync(Ns, a));
    }

    [Fact]
    public async Task DefaultUidFactoryProducesDistinctGuids()
    {
        using var store = new InMemoryStoreConnector();
        var dml = new DmlService(store);
        await dml.Schema.EntityTypes.AddAsync(new AriadneEntityType(Ns, "Place"));

        var first = await dml.Entities.AddAsync(new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Place" });
        var second = await dml.Entities.AddAsync(new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Place" });

        Assert.NotEqual(first, second);
        Assert.True(Guid.TryParse(first, out _));
    }
}
