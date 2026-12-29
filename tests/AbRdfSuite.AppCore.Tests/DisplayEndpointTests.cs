using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class DisplayEndpointTests
{
    [Theory]
    [InlineData("http://localhost:3030/ds/sparql", "localhost:3030/ds/sparql")]
    [InlineData("https://store.example/sparql/", "store.example/sparql")]
    [InlineData("/home/me/data/demo.nq", "demo.nq")]
    [InlineData("", "")]
    public void An_endpoint_or_path_is_shortened_for_display(string input, string expected)
    {
        Assert.Equal(expected, ShellViewModel.DisplayEndpoint(input));
    }
}

public sealed class ConnectionSummaryTests
{
    [Fact]
    public void A_profile_summary_names_the_file_or_the_host_and_path()
    {
        var file = ConnectionProfile.ForFile("Demo", Path.Combine(Path.GetTempPath(), "demo.nq"));
        Assert.Equal("Local file · demo.nq", file.Summary);
        var http = new ConnectionProfile("Fuseki", new Uri("http://localhost:3030/ds/sparql"));
        Assert.Equal("localhost:3030/ds/sparql", http.Summary);
    }
}
