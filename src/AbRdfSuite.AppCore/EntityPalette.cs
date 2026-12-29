using System.Security.Cryptography;
using System.Text;

namespace AbRdfSuite.AppCore;

/// <summary>The curated colours of entity types (ADR 0011): eight hues with a dark-theme and a light-theme value, the same in every view and in exports.</summary>
public static class EntityPalette
{
    /// <summary>The share of the type colour used as the fill of a box, in percent, on a dark surface.</summary>
    public const int DarkFillPercent = 16;

    /// <summary>The share of the type colour used as the fill of a box, in percent, on a light surface.</summary>
    public const int LightFillPercent = 10;

    // Keep in step with UiType1 to UiType8 in src/AbRdfSuite.Ui/Tokens.axaml (a test checks it).
    private static readonly string[] Dark = ["#B58CFF", "#3CC4B4", "#5AA9F0", "#9BBF7A", "#F0A35E", "#E87FA6", "#E5C95A", "#8B96A5"];

    private static readonly string[] Light = ["#7C4DD6", "#0F7A6E", "#1F6FBF", "#527A32", "#A85414", "#B8467A", "#876B08", "#5F6B7A"];

    private static readonly string[] Named = ["person", "company", "project", "city"];

    private static readonly Dictionary<string, int> Chosen = [];

    private static readonly object Gate = new();

    private static TypeColourStore? store;

    /// <summary>Gets the number of hues.</summary>
    public static int Count => Dark.Length;

    /// <summary>Gives the index of the hue of a type: Person, Company, Project and City keep fixed hues, other names get a stable one.</summary>
    /// <param name="typeName">The entity type name.</param>
    /// <returns>A number from 0 to <see cref="Count"/> minus one.</returns>
    public static int IndexFor(string? typeName)
    {
        var name = (typeName ?? string.Empty).Trim();
        lock (Gate)
        {
            if (Chosen.TryGetValue(name.ToLowerInvariant(), out var picked))
            {
                return picked;
            }
        }

        var named = Array.IndexOf(Named, name.ToLowerInvariant());
        if (named >= 0)
        {
            return named;
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(name));
        return 4 + (hash[0] % (Count - 4));
    }

    /// <summary>Gives the colour of a type, the same each time, as <c>#RRGGBB</c>.</summary>
    /// <param name="typeName">The entity type name.</param>
    /// <param name="dark">Whether the dark theme is on.</param>
    /// <param name="overrides">Colours the user chose, by type name; they win over the palette.</param>
    /// <returns>The colour.</returns>
    public static string ColourFor(string? typeName, bool dark, IReadOnlyDictionary<string, string>? overrides = null) =>
        overrides is not null && typeName is not null && overrides.TryGetValue(typeName, out var chosen)
            ? chosen
            : (dark ? Dark : Light)[IndexFor(typeName)];

    /// <summary>Gives the dark or light value of a hue by index.</summary>
    /// <param name="index">The hue, from 0 to <see cref="Count"/> minus one.</param>
    /// <param name="dark">Whether the dark theme is on.</param>
    /// <returns>The colour as <c>#RRGGBB</c>.</returns>
    public static string Hue(int index, bool dark) => (dark ? Dark : Light)[index];

    /// <summary>Gives the opacity of the fill of a box, from 0 to 1.</summary>
    /// <param name="dark">Whether the dark theme is on.</param>
    /// <returns>The opacity.</returns>
    public static double FillOpacity(bool dark) => (dark ? DarkFillPercent : LightFillPercent) / 100.0;

    /// <summary>Starts using a store: loads the hues the user chose and saves later choices to it.</summary>
    /// <param name="colours">The store, or <see langword="null"/> to forget the choices and stop saving.</param>
    public static void UseStore(TypeColourStore? colours)
    {
        lock (Gate)
        {
            store = colours;
            Chosen.Clear();
            if (colours is not null)
            {
                foreach (var (name, hue) in colours.Load())
                {
                    Chosen[name] = hue;
                }
            }
        }
    }

    /// <summary>Tells whether the user chose a hue for a type.</summary>
    /// <param name="typeName">The entity type name.</param>
    /// <returns><see langword="true"/> when the colour is not the default one.</returns>
    public static bool IsChosen(string? typeName)
    {
        lock (Gate)
        {
            return Chosen.ContainsKey((typeName ?? string.Empty).Trim().ToLowerInvariant());
        }
    }

    /// <summary>Chooses a hue for a type, or goes back to the default one.</summary>
    /// <param name="typeName">The entity type name.</param>
    /// <param name="hue">The hue from 0 to <see cref="Count"/> minus one, or <see langword="null"/> to reset.</param>
    public static void Choose(string typeName, int? hue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(typeName);
        if (hue is < 0 or >= 8)
        {
            throw new ArgumentOutOfRangeException(nameof(hue));
        }

        lock (Gate)
        {
            var key = typeName.Trim().ToLowerInvariant();
            if (hue is { } value)
            {
                Chosen[key] = value;
            }
            else
            {
                Chosen.Remove(key);
            }

            store?.Save(Chosen);
        }
    }
}
