using System.Text.RegularExpressions;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class EntityPaletteTests
{
    private static readonly string[] NamedTypes = ["Person", "Company", "Project", "City"];

    [Fact]
    public void The_four_named_types_have_fixed_distinct_hues_in_both_themes()
    {
        foreach (var dark in (bool[])[true, false])
        {
            var colours = NamedTypes.Select(t => EntityPalette.ColourFor(t, dark)).ToList();
            Assert.Equal(4, colours.Distinct().Count());
        }

        Assert.Equal(EntityPalette.ColourFor("person", true), EntityPalette.ColourFor(" Person ", true));
        Assert.Equal("#B58CFF", EntityPalette.ColourFor("Person", true));
        Assert.Equal("#0F7A6E", EntityPalette.ColourFor("Company", false));
    }

    [Fact]
    public void Other_types_get_a_stable_hue_from_the_rest_of_the_palette()
    {
        var first = EntityPalette.IndexFor("Invoice");
        Assert.Equal(first, EntityPalette.IndexFor("Invoice"));
        Assert.InRange(first, 4, EntityPalette.Count - 1);
        Assert.Matches("^#[0-9A-F]{6}$", EntityPalette.ColourFor("Invoice", false));
    }

    [Fact]
    public void A_colour_the_user_chose_wins()
    {
        var overrides = new Dictionary<string, string> { ["Person"] = "#112233" };
        Assert.Equal("#112233", EntityPalette.ColourFor("Person", true, overrides));
        Assert.Equal(EntityPalette.ColourFor("Company", true), EntityPalette.ColourFor("Company", true, overrides));
    }

    [Fact]
    public void The_fill_is_fainter_on_light()
    {
        Assert.Equal(0.16, EntityPalette.FillOpacity(true));
        Assert.Equal(0.10, EntityPalette.FillOpacity(false));
    }

    [Fact]
    public void The_palette_matches_the_type_tokens_of_the_Ui_project()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "AbRdfSuite.slnx")))
        {
            dir = dir.Parent!;
        }

        var xaml = File.ReadAllText(Path.Combine(dir.FullName, "src", "AbRdfSuite.Ui", "Tokens.axaml"));
        foreach (var (theme, dark) in new[] { ("Dark", true), ("Light", false) })
        {
            var block = Regex.Match(xaml, $"<ResourceDictionary x:Key=\"{theme}\">(.*?)</ResourceDictionary>", RegexOptions.Singleline).Groups[1].Value;
            for (var i = 0; i < EntityPalette.Count; i++)
            {
                var token = Regex.Match(block, $"x:Key=\"UiType{i + 1}\" Color=\"(#[0-9A-Fa-f]{{6}})\"").Groups[1].Value;
                Assert.Equal(EntityPalette.Hue(i, dark), token.ToUpperInvariant());
            }
        }
    }
}

/// <summary>The hue a user chooses for a type (issue 99).</summary>
public sealed class EntityColourChoiceTests
{
    [Fact]
    public void A_chosen_hue_wins_survives_a_restart_and_can_be_reset()
    {
        var path = Path.Combine(Path.GetTempPath(), "abrdf-colours-" + Guid.NewGuid().ToString("N"), "type-colours.json");
        try
        {
            EntityPalette.UseStore(new TypeColourStore(path));
            var before = EntityPalette.ColourFor("ZzChoiceType", true);
            var wanted = (EntityPalette.IndexFor("ZzChoiceType") + 1) % EntityPalette.Count;
            EntityPalette.Choose("ZzChoiceType", wanted);
            Assert.Equal(EntityPalette.Hue(wanted, true), EntityPalette.ColourFor(" zzchoicetype ", true));
            Assert.Equal(EntityPalette.Hue(wanted, false), EntityPalette.ColourFor("ZzChoiceType", false));
            Assert.True(EntityPalette.IsChosen("ZzChoiceType"));

            EntityPalette.UseStore(null);
            Assert.Equal(before, EntityPalette.ColourFor("ZzChoiceType", true));
            EntityPalette.UseStore(new TypeColourStore(path));
            Assert.Equal(EntityPalette.Hue(wanted, true), EntityPalette.ColourFor("ZzChoiceType", true));

            EntityPalette.Choose("ZzChoiceType", null);
            Assert.Equal(before, EntityPalette.ColourFor("ZzChoiceType", true));
            EntityPalette.UseStore(new TypeColourStore(path));
            Assert.False(EntityPalette.IsChosen("ZzChoiceType"));
        }
        finally
        {
            EntityPalette.UseStore(null);
            if (Directory.Exists(Path.GetDirectoryName(path)!))
            {
                Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
            }
        }
    }

    [Fact]
    public void A_damaged_file_gives_no_choices()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, "{ not json");
        try
        {
            Assert.Empty(new TypeColourStore(path).Load());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
