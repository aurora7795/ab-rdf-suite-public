using AbRdfSuite.Ariadne.Reports;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Reports;

public sealed class ReportServiceTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector _store = new();
    private readonly ReportService _reports;

    public ReportServiceTests()
    {
        _reports = new ReportService(_store);
    }

    public void Dispose() => _store.Dispose();

    private Task SeedAsync(string triples) =>
        _store.SeedAsync($"INSERT DATA {{ GRAPH <http://example.org/> {{ {triples} }} }}");

    [Fact]
    public async Task Owned_FollowsLinksTransitivelyAndSkipsTypesAndLiterals()
    {
        await SeedAsync(
            $"<{Ns}a> a <{Ns}Person> ; <{Ns}name> \"A\" ; <{Ns}owns> <{Ns}b> . <{Ns}b> <{Ns}owns> <{Ns}c> . <{Ns}c> <{Ns}owns> <{Ns}d> . <{Ns}x> <{Ns}owns> <{Ns}a> .");

        var owned = await _reports.GetOwnedAsync(Ns, "a");

        Assert.Equal([Ns + "b", Ns + "c", Ns + "d"], owned);
    }

    [Fact]
    public async Task Owned_ListsEachIriOnceAndTerminatesOnCycles()
    {
        await SeedAsync(
            $"<{Ns}a> <{Ns}owns> <{Ns}b> , <{Ns}c> . <{Ns}b> <{Ns}owns> <{Ns}c> . <{Ns}c> <{Ns}owns> <{Ns}a> .");

        var owned = await _reports.GetOwnedAsync(Ns, "a");

        Assert.Equal([Ns + "b", Ns + "c"], owned);
    }

    [Fact]
    public async Task Owned_OfAnEntityThatOwnsNothingIsEmpty()
    {
        await SeedAsync($"<{Ns}a> a <{Ns}Person> ; <{Ns}name> \"A\" .");

        Assert.Empty(await _reports.GetOwnedAsync(Ns, "a"));
    }

    [Fact]
    public async Task Owners_StartWithTheEntityThenListEveryOwnerOnce()
    {
        await SeedAsync(
            $"<{Ns}top> <{Ns}owns> <{Ns}mid> . <{Ns}mid> <{Ns}owns> <{Ns}leaf> . <{Ns}side> <{Ns}owns> <{Ns}leaf> . <{Ns}leaf> a <{Ns}Thing> .");

        var owners = await _reports.GetOwnersAsync(Ns, "leaf");

        Assert.Equal([Ns + "leaf", Ns + "mid", Ns + "side", Ns + "top"], owners);
    }

    [Fact]
    public async Task Owners_OfAnUnownedEntityIsJustTheEntity()
    {
        await SeedAsync($"<{Ns}a> a <{Ns}Thing> .");

        Assert.Equal([Ns + "a"], await _reports.GetOwnersAsync(Ns, "a"));
    }

    [Fact]
    public async Task Owners_TerminatesOnCyclesAndDoesNotRepeatTheEntity()
    {
        await SeedAsync($"<{Ns}a> <{Ns}owns> <{Ns}b> . <{Ns}b> <{Ns}owns> <{Ns}a> .");

        Assert.Equal([Ns + "a", Ns + "b"], await _reports.GetOwnersAsync(Ns, "a"));
    }
}
