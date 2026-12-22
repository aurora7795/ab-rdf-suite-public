using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Exceptions;

public class ExceptionTests
{
    [Fact]
    public void AllEngineExceptionsDeriveFromGeneralException()
    {
        var link = new AriadneLink("n", "a", "n", "b", "n", "knows");

        Assert.IsAssignableFrom<AriadneGeneralException>(new AriadneAliasMissingException(new ParameterPair("q", "p")));
        Assert.IsAssignableFrom<AriadneGeneralException>(new AriadneDomainRangeException("knows", "Person", "Place"));
        Assert.IsAssignableFrom<AriadneGeneralException>(new AriadneDuplicateLinkException(link));
        Assert.IsAssignableFrom<AriadneGeneralException>(new AriadneRecordMissingException("delete", "entity", "x"));
        Assert.IsAssignableFrom<AriadneGeneralException>(new AriadneTransactionException(true));
    }

    [Fact]
    public void AliasMissing_ExposesParameterAndNamesIt()
    {
        var ex = new AriadneAliasMissingException(new ParameterPair("q", "p"));

        Assert.Equal("p", ex.ParameterMissing.Parameter);
        Assert.Contains("'p'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AliasMissing_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => new AriadneAliasMissingException(null!));
    }

    [Fact]
    public void DomainRange_ExposesParts()
    {
        var ex = new AriadneDomainRangeException("knows", "Person", "Place");

        Assert.Equal(("knows", "Person", "Place"), (ex.AttributeOfException, ex.Domain, ex.Range));
        Assert.Contains("knows", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DuplicateLink_ExposesLink()
    {
        var link = new AriadneLink("n", "a", "n", "b", "n", "knows");

        Assert.Same(link, new AriadneDuplicateLinkException(link).DuplicateLink);
    }

    [Fact]
    public void RecordMissing_ExposesParts()
    {
        var ex = new AriadneRecordMissingException("delete", "entity", "x");

        Assert.Equal(("delete", "entity", "x"), (ex.OperationFailed, ex.ItemTypeMissing, ex.ItemMissing));
        Assert.Contains("entity 'x'", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Transaction_RecordsWhereItFailed(bool atBegin)
    {
        Assert.Equal(atBegin, new AriadneTransactionException(atBegin).ErrorAtBeginTransaction);
    }

    [Fact]
    public void General_KeepsInnerException()
    {
        var inner = new InvalidOperationException("boom");

        Assert.Same(inner, new AriadneGeneralException("outer", inner).InnerException);
    }
}
