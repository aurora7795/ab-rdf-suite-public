using AbRdfSuite.Ariadne.Model;

namespace AbRdfSuite.Ariadne.Exceptions;

/// <summary>Raised when a query script uses a parameter alias that the caller did not supply.</summary>
public class AriadneAliasMissingException : AriadneGeneralException
{
    /// <summary>Initializes a new instance of the <see cref="AriadneAliasMissingException"/> class.</summary>
    /// <param name="parameterMissing">The alias and parameter that have no value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="parameterMissing"/> is null.</exception>
    public AriadneAliasMissingException(ParameterPair parameterMissing)
        : base(FormatMessage(parameterMissing))
    {
        ParameterMissing = parameterMissing;
    }

    /// <summary>Gets the alias and parameter that have no value.</summary>
    public ParameterPair ParameterMissing { get; }

    private static string FormatMessage(ParameterPair parameterMissing)
    {
        ArgumentNullException.ThrowIfNull(parameterMissing);
        return $"No value was supplied for parameter '{parameterMissing.Parameter}' (alias '{parameterMissing.QueryAs}').";
    }
}
