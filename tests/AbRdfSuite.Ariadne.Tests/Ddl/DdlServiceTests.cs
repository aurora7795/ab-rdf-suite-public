using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Ddl;

public sealed class DdlServiceTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";
    private const string Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#type";
    private const string Domain = "http://www.w3.org/2000/01/rdf-schema#domain";
    private const string Range = "http://www.w3.org/2000/01/rdf-schema#range";
    private const string Graph = "http://example.org/";

    private readonly InMemoryStoreConnector _store = new();
    private readonly DdlService _ddl;

    public DdlServiceTests()
    {
        _ddl = new DdlService(_store);
    }

    public void Dispose() => _store.Dispose();

    private async Task<AriadneEntityType> AddPersonAsync()
    {
        var person = new AriadneEntityType(Ns, "Person");
        person.EntAttributes.Add(new AriadneAttributeType { AttributeName = "age", DataType = "integer" });
        person.EntAttributes.Add(new AriadneAttributeType { AttributeName = "name", DataType = "string" });
        await _ddl.EntityTypes.AddAsync(person);
        return person;
    }

    [Fact]
    public async Task AddEntityType_StoresClassLabelAndAttributeTypesInAuthorityGraph()
    {
        await AddPersonAsync();

        Assert.True(await _ddl.EntityTypes.ExistsAsync(Ns, "Person"));
        Assert.True(await _ddl.AttributeTypes.ExistsAsync(Ns, "age"));
        Assert.Equal("integer", await _ddl.AttributeTypes.GetDataTypeAsync(Ns, "age"));
        Assert.Equal(Graph, _store.GraphOf(Ns + "Person", Rdf, "http://www.w3.org/2002/07/owl#Class"));
        Assert.Equal(Graph, _store.GraphOf(Ns + "age", Domain, Ns + "Person"));
        var attributes = await _ddl.AttributeTypes.GetForEntityTypeAsync(Ns, "Person");
        Assert.Equal(["age", "name"], attributes.Select(a => a.AttributeName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AddEntityType_DefaultGraphStrategyWritesToDefaultGraph()
    {
        var ddl = new DdlService(_store, DdlGraphs.DefaultGraph);

        await ddl.EntityTypes.AddAsync(new AriadneEntityType(Ns, "Place"));

        Assert.Equal(string.Empty, _store.GraphOf(Ns + "Place", Rdf, "http://www.w3.org/2002/07/owl#Class"));
    }

    [Fact]
    public async Task AddEntityType_TwiceThrows()
    {
        await AddPersonAsync();

        await Assert.ThrowsAsync<AriadneGeneralException>(() => _ddl.EntityTypes.AddAsync(new AriadneEntityType(Ns, "Person")));
    }

    [Fact]
    public async Task AddEntityType_BindsExistingAttributeTypeInsteadOfRecreatingIt()
    {
        await AddPersonAsync();
        var employee = new AriadneEntityType(Ns, "Employee");
        employee.EntAttributes.Add(new AriadneAttributeType { AttributeName = "name", DataType = "string" });

        await _ddl.EntityTypes.AddAsync(employee);

        Assert.True(await _ddl.AttributeTypes.IsBoundToMultipleDomainsAsync(Ns, "name"));
    }

    [Fact]
    public async Task AddEntityType_QuotesInLabelCannotInjectSparql()
    {
        var type = new AriadneEntityType(Ns, "Thing") { EntityLabel = "x' } ; DROP ALL ; INSERT DATA { <urn:a> <urn:b> '" };

        await _ddl.EntityTypes.AddAsync(type);

        Assert.True(await _ddl.EntityTypes.ExistsAsync(Ns, "Thing"));
        Assert.Equal(3, _store.TripleCount);
    }

    [Fact]
    public async Task AddAttributeType_WithUnknownDomainThrowsAndWritesNothing()
    {
        var attribute = new AriadneAttributeType { AttributeNamespace = Ns, AttributeName = "age", DataType = "integer" };
        attribute.Domains.Add(new SemanticUri(Ns, "Nope"));

        await Assert.ThrowsAsync<AriadneGeneralException>(() => _ddl.AttributeTypes.AddAsync(attribute));

        Assert.Equal(0, _store.TripleCount);
    }

    [Fact]
    public async Task ChangeDataType_WithoutInstancesReplacesRange()
    {
        await AddPersonAsync();

        await _ddl.AttributeTypes.ChangeDataTypeAsync(Ns, "age", "decimal");

        Assert.Equal("decimal", await _ddl.AttributeTypes.GetDataTypeAsync(Ns, "age"));
        Assert.Null(_store.GraphOf(Ns + "age", Range, "http://www.w3.org/2001/XMLSchema#integer"));
    }

    [Fact]
    public async Task ChangeDataType_WithInstancesThrows()
    {
        await AddPersonAsync();
        await _store.SeedAsync($"INSERT DATA {{ <{Ns}p1> <{Ns}age> \"3\" }}");

        await Assert.ThrowsAsync<AriadneGeneralException>(() => _ddl.AttributeTypes.ChangeDataTypeAsync(Ns, "age", "decimal"));
    }

    [Fact]
    public async Task ChangeDataType_ForMissingAttributeTypeThrowsRecordMissing()
    {
        await Assert.ThrowsAsync<AriadneRecordMissingException>(() => _ddl.AttributeTypes.ChangeDataTypeAsync(Ns, "age", "decimal"));
    }

    [Fact]
    public async Task RenameAttributeType_MovesMetadataAndValues()
    {
        await AddPersonAsync();
        await _store.SeedAsync($"INSERT DATA {{ GRAPH <{Graph}> {{ <{Ns}p1> <{Ns}age> \"3\" }} }}");

        await _ddl.AttributeTypes.RenameAsync(Ns, "age", "years");

        Assert.False(await _ddl.AttributeTypes.ExistsAsync(Ns, "age"));
        Assert.True(await _ddl.AttributeTypes.ExistsAsync(Ns, "years"));
        Assert.Equal("integer", await _ddl.AttributeTypes.GetDataTypeAsync(Ns, "years"));
        Assert.Equal(Graph, _store.GraphOf(Ns + "years", Domain, Ns + "Person"));
        var values = await _store.QueryAsync($"SELECT ?v WHERE {{ GRAPH ?g {{ <{Ns}p1> <{Ns}years> ?v }} }}");
        Assert.Equal("3", Assert.Single(values.Rows)["v"]);
    }

    [Fact]
    public async Task RemoveDomain_DeletesAttributeValuesButKeepsTheEntity()
    {
        await AddPersonAsync();
        await _store.SeedAsync(
            $"INSERT DATA {{ GRAPH <{Graph}> {{ <{Ns}p1> <{Rdf}> <{Ns}Person> . <{Ns}p1> <{Ns}age> \"3\" . <{Ns}p1> <{Ns}name> \"Al\" }} }}");

        await _ddl.AttributeTypes.RemoveDomainAsync(Ns, "age", new SemanticUri(Ns, "Person"));

        Assert.False(await _ddl.AttributeTypes.IsEntityTypeInDomainAsync(Ns, "Person", Ns, "age"));
        var remaining = await _store.QueryAsync($"SELECT ?p WHERE {{ GRAPH ?g {{ <{Ns}p1> ?p ?o }} }}");
        Assert.Equal([Ns + "name", Rdf], remaining.Rows.Select(r => r["p"]!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AddDomain_IsIdempotent()
    {
        await AddPersonAsync();
        await _ddl.EntityTypes.AddAsync(new AriadneEntityType(Ns, "Pet"));

        Assert.True(await _ddl.AttributeTypes.AddDomainAsync(Ns, "name", new SemanticUri(Ns, "Pet")));
        Assert.False(await _ddl.AttributeTypes.AddDomainAsync(Ns, "name", new SemanticUri(Ns, "Pet")));
    }

    [Fact]
    public async Task GetNamespaceInEntityType_ReturnsNamespaceOrThrows()
    {
        await AddPersonAsync();

        Assert.Equal(Ns, await _ddl.AttributeTypes.GetNamespaceInEntityTypeAsync(Ns, "Person", "age"));
        await Assert.ThrowsAsync<AriadneGeneralException>(() => _ddl.AttributeTypes.GetNamespaceInEntityTypeAsync(Ns, "Person", "missing"));
    }

    [Fact]
    public async Task DeleteEntityType_RemovesInstancesLinksAndOwnAttributeTypes()
    {
        await AddPersonAsync();
        await _ddl.EntityTypes.AddAsync(new AriadneEntityType(Ns, "Pet"));
        await _ddl.AttributeTypes.AddDomainAsync(Ns, "name", new SemanticUri(Ns, "Pet"));
        var knows = new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeName = "owns" };
        knows.Domains.Add(new SemanticUri(Ns, "Person"));
        knows.Ranges.Add(new SemanticUri(Ns, "Pet"));
        await _ddl.LinkTypes.AddAsync(knows);
        await _store.SeedAsync(
            $"INSERT DATA {{ GRAPH <{Graph}> {{ <{Ns}p1> <{Rdf}> <{Ns}Person> . <{Ns}p1> <{Ns}age> \"3\" . <{Ns}f1> <{Rdf}> <{Ns}Pet> . <{Ns}p1> <{Ns}owns> <{Ns}f1> }} }}");

        await _ddl.EntityTypes.DeleteAsync(Ns, "Pet");

        Assert.False(await _ddl.EntityTypes.ExistsAsync(Ns, "Pet"));
        Assert.True(await _ddl.EntityTypes.ExistsAsync(Ns, "Person"));
        var survivors = await _store.QueryAsync($"SELECT ?p ?o WHERE {{ GRAPH ?g {{ <{Ns}p1> ?p ?o }} }}");
        Assert.DoesNotContain(survivors.Rows, r => r["p"] == Ns + "owns");
        Assert.Contains(survivors.Rows, r => r["p"] == Ns + "age");
        Assert.True(await _ddl.AttributeTypes.ExistsAsync(Ns, "name"));
        Assert.False(await _ddl.AttributeTypes.IsEntityTypeInDomainAsync(Ns, "Pet", Ns, "name"));
        Assert.False(await _ddl.LinkTypes.ExistsAsync(Ns, "owns") && (await _store.QueryAsync($"ASK {{ GRAPH ?g {{ <{Ns}owns> <{Range}> <{Ns}Pet> }} }}")).AskResult == true);
    }

    [Fact]
    public async Task DeleteEntityType_Missing_Throws()
    {
        await Assert.ThrowsAsync<AriadneGeneralException>(() => _ddl.EntityTypes.DeleteAsync(Ns, "Nope"));
    }

    [Fact]
    public async Task DeleteEntityType_DeletesAttributeTypeUsedByOnlyThatEntityType()
    {
        await AddPersonAsync();

        await _ddl.EntityTypes.DeleteAsync(Ns, "Person");

        Assert.False(await _ddl.AttributeTypes.ExistsAsync(Ns, "age"));
        Assert.Equal(0, _store.TripleCount);
    }

    [Fact]
    public async Task RenameEntityType_UpdatesInstancesDomainsRangesAndMetadata()
    {
        await AddPersonAsync();
        await _ddl.EntityTypes.AddAsync(new AriadneEntityType(Ns, "Pet"));
        var owns = new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeName = "owns" };
        owns.Domains.Add(new SemanticUri(Ns, "Person"));
        owns.Ranges.Add(new SemanticUri(Ns, "Person"));
        await _ddl.LinkTypes.AddAsync(owns);
        await _store.SeedAsync($"INSERT DATA {{ GRAPH <{Graph}> {{ <{Ns}p1> <{Rdf}> <{Ns}Person> }} }}");

        await _ddl.EntityTypes.RenameAsync(Ns, "Person", "Human");

        Assert.False(await _ddl.EntityTypes.ExistsAsync(Ns, "Person"));
        Assert.True(await _ddl.EntityTypes.ExistsAsync(Ns, "Human"));
        Assert.Equal(["p1"], await _ddl.EntityTypes.GetUidsAsync(Ns, "Human"));
        Assert.Equal(Graph, _store.GraphOf(Ns + "age", Domain, Ns + "Human"));
        Assert.Equal(Graph, _store.GraphOf(Ns + "owns", Domain, Ns + "Human"));
        Assert.Equal(Graph, _store.GraphOf(Ns + "owns", Range, Ns + "Human"));
    }

    [Fact]
    public async Task AlterEntityType_AppliesRenameAddRemoveAndModify()
    {
        await AddPersonAsync();
        var alter = new AriadneEntityType(Ns, "Person") { EntityTypeNewName = "Human" };
        alter.EntAttribsToAdd.Add(new AriadneAttributeType { AttributeName = "email", DataType = "string" });
        alter.EntAttribsToRemove.Add(new AriadneAttributeType { AttributeName = "name" });
        alter.EntAttribsToModify.Add(new AriadneAttributeType { AttributeName = "age", AttributeNewName = "years", DataType = "decimal" });

        await _ddl.EntityTypes.AlterAsync(alter);

        Assert.True(await _ddl.EntityTypes.ExistsAsync(Ns, "Human"));
        Assert.True(await _ddl.AttributeTypes.IsEntityTypeInDomainAsync(Ns, "Human", Ns, "email"));
        Assert.False(await _ddl.AttributeTypes.IsEntityTypeInDomainAsync(Ns, "Human", Ns, "name"));
        Assert.Equal("decimal", await _ddl.AttributeTypes.GetDataTypeAsync(Ns, "years"));
    }

    [Fact]
    public async Task AlterEntityType_Missing_Throws()
    {
        await Assert.ThrowsAsync<AriadneRecordMissingException>(() => _ddl.EntityTypes.AlterAsync(new AriadneEntityType(Ns, "Nope")));
    }

    [Fact]
    public async Task BindAndUnbindAttribute_RequireBothToExist()
    {
        await AddPersonAsync();
        await _ddl.EntityTypes.AddAsync(new AriadneEntityType(Ns, "Pet"));

        await _ddl.EntityTypes.BindAttributeAsync(Ns, "Pet", "name");
        Assert.True(await _ddl.AttributeTypes.IsEntityTypeInDomainAsync(Ns, "Pet", Ns, "name"));
        await _ddl.EntityTypes.UnbindAttributeAsync(Ns, "Pet", Ns, "name");
        Assert.False(await _ddl.AttributeTypes.IsEntityTypeInDomainAsync(Ns, "Pet", Ns, "name"));
        await Assert.ThrowsAsync<AriadneGeneralException>(() => _ddl.EntityTypes.BindAttributeAsync(Ns, "Nope", "name"));
        await Assert.ThrowsAsync<AriadneGeneralException>(() => _ddl.EntityTypes.BindAttributeAsync(Ns, "Pet", "nope"));
    }

    [Fact]
    public async Task AddLinkType_StoresDomainRangeAndSymmetry()
    {
        await AddPersonAsync();
        var knows = new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeName = "knows", IsUniDirectional = true };
        knows.Domains.Add(new SemanticUri(Ns, "Person"));
        knows.Ranges.Add(new SemanticUri(Ns, "Person"));

        await _ddl.LinkTypes.AddAsync(knows);

        Assert.True(await _ddl.LinkTypes.ExistsAsync(Ns, "knows"));
        Assert.True(await _ddl.LinkTypes.IsUniDirectionalAsync(Ns, "knows"));
        Assert.Equal(Graph, _store.GraphOf(Ns + "knows", Range, Ns + "Person"));
    }

    [Fact]
    public async Task AddLinkType_UnknownRangeThrowsAndWritesNothing()
    {
        var link = new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeName = "knows" };
        link.Ranges.Add(new SemanticUri(Ns, "Nope"));

        await Assert.ThrowsAsync<AriadneGeneralException>(() => _ddl.LinkTypes.AddAsync(link));

        Assert.Equal(0, _store.TripleCount);
    }

    [Fact]
    public async Task AddLinkType_TwiceThrows()
    {
        var link = new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeName = "knows" };
        await _ddl.LinkTypes.AddAsync(link);

        await Assert.ThrowsAsync<AriadneGeneralException>(() => _ddl.LinkTypes.AddAsync(link));
    }

    [Fact]
    public async Task SetUniDirectional_TogglesAndReportsNoChange()
    {
        await _ddl.LinkTypes.AddAsync(new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeName = "knows" });

        Assert.True(await _ddl.LinkTypes.SetUniDirectionalAsync(Ns, "knows", true));
        Assert.False(await _ddl.LinkTypes.SetUniDirectionalAsync(Ns, "knows", true));
        Assert.True(await _ddl.LinkTypes.SetUniDirectionalAsync(Ns, "knows", false));
        Assert.False(await _ddl.LinkTypes.IsUniDirectionalAsync(Ns, "knows"));
    }

    [Fact]
    public async Task RenameLinkType_MovesMetadataAndLinks()
    {
        await AddPersonAsync();
        var link = new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeName = "knows" };
        link.Domains.Add(new SemanticUri(Ns, "Person"));
        await _ddl.LinkTypes.AddAsync(link);
        await _store.SeedAsync($"INSERT DATA {{ GRAPH <{Graph}> {{ <{Ns}a> <{Ns}knows> <{Ns}b> }} }}");

        await _ddl.LinkTypes.RenameAsync(Ns, "knows", "friendOf");

        Assert.False(await _ddl.LinkTypes.ExistsAsync(Ns, "knows"));
        Assert.True(await _ddl.LinkTypes.ExistsAsync(Ns, "friendOf"));
        Assert.Equal(Graph, _store.GraphOf(Ns + "a", Ns + "friendOf", Ns + "b"));
        Assert.Equal(Graph, _store.GraphOf(Ns + "friendOf", Domain, Ns + "Person"));
    }

    [Fact]
    public async Task AlterLinkType_AppliesDomainRangeAndDirectionChanges()
    {
        await AddPersonAsync();
        await _ddl.EntityTypes.AddAsync(new AriadneEntityType(Ns, "Pet"));
        var link = new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeName = "owns" };
        link.Domains.Add(new SemanticUri(Ns, "Person"));
        link.Ranges.Add(new SemanticUri(Ns, "Person"));
        await _ddl.LinkTypes.AddAsync(link);

        var alter = new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeOriginalName = "owns", LinkTypeName = "keeps", ChangeDirectionality = true, IsUniDirectional = true };
        alter.RangesToAdd.Add(new SemanticUri(Ns, "Pet"));
        alter.RangesToRemove.Add(new SemanticUri(Ns, "Person"));
        alter.DomainsToRemove.Add(new SemanticUri(Ns, "Person"));
        alter.DomainsToAdd.Add(new SemanticUri(Ns, "Pet"));
        await _ddl.LinkTypes.AlterAsync(alter);

        Assert.True(await _ddl.LinkTypes.ExistsAsync(Ns, "keeps"));
        Assert.True(await _ddl.LinkTypes.IsUniDirectionalAsync(Ns, "keeps"));
        Assert.Equal(Graph, _store.GraphOf(Ns + "keeps", Range, Ns + "Pet"));
        Assert.Null(_store.GraphOf(Ns + "keeps", Range, Ns + "Person"));
        Assert.Equal(Graph, _store.GraphOf(Ns + "keeps", Domain, Ns + "Pet"));
        Assert.Null(_store.GraphOf(Ns + "keeps", Domain, Ns + "Person"));
    }

    [Fact]
    public async Task DeleteLinkType_RemovesLinksAndMetadata()
    {
        await _ddl.LinkTypes.AddAsync(new AriadneLinkType { LinkTypeNamespace = Ns, LinkTypeName = "knows" });
        await _store.SeedAsync($"INSERT DATA {{ GRAPH <{Graph}> {{ <{Ns}a> <{Ns}knows> <{Ns}b> }} }}");

        await _ddl.LinkTypes.DeleteAsync(Ns, "knows");

        Assert.Equal(0, _store.TripleCount);
        await Assert.ThrowsAsync<AriadneRecordMissingException>(() => _ddl.LinkTypes.DeleteAsync(Ns, "knows"));
    }

    [Fact]
    public async Task DeleteEntityLinks_RemovesLinksInBothDirections()
    {
        await _store.SeedAsync($"INSERT DATA {{ GRAPH <{Graph}> {{ <{Ns}a> <{Ns}knows> <{Ns}b> . <{Ns}c> <{Ns}knows> <{Ns}a> . <{Ns}c> <{Ns}knows> <{Ns}d> }} }}");

        await _ddl.LinkTypes.DeleteEntityLinksAsync(Ns, "a");

        Assert.Equal(1, _store.TripleCount);
    }

    [Fact]
    public async Task FullIriNamesAreAcceptedAsWellAsLocalNames()
    {
        await AddPersonAsync();

        Assert.True(await _ddl.EntityTypes.ExistsAsync("ignored:", Ns + "Person"));
        Assert.True(await _ddl.AttributeTypes.ExistsAsync("ignored:", Ns + "age"));
    }

    [Fact]
    public async Task EveryUpdateIsValidSparql11()
    {
        // The in-memory connector parses each update; reaching this point without an exception proves the syntax.
        await AddPersonAsync();
        await _ddl.EntityTypes.RenameAsync(Ns, "Person", "Human");
        await _ddl.EntityTypes.DeleteAsync(Ns, "Human");

        Assert.NotEmpty(_store.Updates);
        Assert.All(_store.Updates, update => Assert.DoesNotContain("MODIFY GRAPH", update, StringComparison.Ordinal));
    }
}
