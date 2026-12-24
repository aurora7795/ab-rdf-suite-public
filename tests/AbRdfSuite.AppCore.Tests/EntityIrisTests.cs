using AbRdfSuite.AppCore;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class EntityIrisTests
{
    [Theory]
    [InlineData("http://example.org/ont#e1", "http://example.org/ont#", "e1")]
    [InlineData("http://example.org/a/e1", "http://example.org/a/", "e1")]
    [InlineData("urn:ariadne:e1", "urn:ariadne:", "e1")]
    [InlineData("urn:uuid:1234", "urn:uuid:", "1234")]
    [InlineData("plain", "", "plain")]
    public void An_entity_iri_splits_into_namespace_and_identifier(string iri, string expectedNamespace, string expectedUid) =>
        Assert.Equal((expectedNamespace, expectedUid), EntityIris.Split(iri));
}
