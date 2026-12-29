using AbRdfSuite.Ariadne.Eql;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Eql;

/// <summary>Runs every case in <c>tests/golden</c> (captured from the legacy parser) against the new parser.</summary>
public sealed class GoldenEqlTests
{
    private static readonly string GoldenDirectory = FindGoldenDirectory();

    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(Path.Combine(GoldenDirectory, "inputs"), "*.eql").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileNameWithoutExtension(file));
        }

        return data;
    }

    [Fact]
    public void Golden_directory_has_the_expected_number_of_cases() => Assert.Equal(46, Cases().Count);

    /// <summary>
    /// Every statement the legacy parser accepted must parse and be rejected by none of the checks; every statement it rejected
    /// (a <c>.err</c> file) must raise <see cref="EqlSyntaxException"/>. What each accepted statement means is pinned by
    /// <see cref="GoldenSparqlTests"/>, which compares the SPARQL it sends with <c>tests/golden/sparql</c>.
    /// </summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void Accepts_and_rejects_what_the_legacy_parser_did(string name)
    {
        var input = File.ReadAllText(Path.Combine(GoldenDirectory, "inputs", name + ".eql"));
        if (File.Exists(Path.Combine(GoldenDirectory, "outputs", name + ".err")))
        {
            Assert.Throws<EqlSyntaxException>(() => EqlParser.ParseStatement(input));
        }
        else
        {
            Assert.NotNull(EqlParser.ParseStatement(input));
        }
    }

    /// <summary>Gets the golden inputs that the parser accepts (those without an <c>.err</c> output), in file name order.</summary>
    internal static IEnumerable<(string Name, string Text)> ValidCases() =>
        Directory.GetFiles(Path.Combine(GoldenDirectory, "inputs"), "*.eql").Order(StringComparer.Ordinal)
            .Where(f => !File.Exists(Path.Combine(GoldenDirectory, "outputs", Path.GetFileNameWithoutExtension(f) + ".err")))
            .Select(f => (Path.GetFileNameWithoutExtension(f), File.ReadAllText(f)));

    /// <summary>Gets the folder that holds the recorded answers and SPARQL of the rich script.</summary>
    internal static string ScriptDirectory => Path.Combine(GoldenDirectory, "script");

    /// <summary>Gets the folder that holds the recorded SPARQL, one file per accepted statement.</summary>
    internal static string SparqlDirectory => Path.Combine(GoldenDirectory, "sparql");

    private static string FindGoldenDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "tests", "golden", "inputs")))
        {
            directory = directory.Parent;
        }

        return directory is null ? throw new DirectoryNotFoundException("tests/golden not found") : Path.Combine(directory.FullName, "tests", "golden");
    }
}
