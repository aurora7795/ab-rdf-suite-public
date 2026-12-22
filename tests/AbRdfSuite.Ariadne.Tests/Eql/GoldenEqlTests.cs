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

    [Theory]
    [MemberData(nameof(Cases))]
    public void Matches_the_golden_file(string name)
    {
        var input = File.ReadAllText(Path.Combine(GoldenDirectory, "inputs", name + ".eql"));
        var expectedXml = Path.Combine(GoldenDirectory, "outputs", name + ".xml");
        if (File.Exists(expectedXml))
        {
            Assert.Equal(File.ReadAllText(expectedXml), EqlParser.Parse(input));
        }
        else
        {
            Assert.True(File.Exists(Path.Combine(GoldenDirectory, "outputs", name + ".err")), $"No golden output for {name}");
            Assert.Throws<EqlSyntaxException>(() => EqlParser.Parse(input));
        }
    }

    /// <summary>Gets the golden inputs that the parser accepts (those with an XML output), in file name order.</summary>
    internal static IEnumerable<string> ValidStatements() =>
        Directory.GetFiles(Path.Combine(GoldenDirectory, "inputs"), "*.eql").Order(StringComparer.Ordinal)
            .Where(f => File.Exists(Path.Combine(GoldenDirectory, "outputs", Path.GetFileNameWithoutExtension(f) + ".xml")))
            .Select(File.ReadAllText);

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
