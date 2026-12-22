using AbRdfSuite.AppCore;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class EditorToolsTests
{
    private static string Apply(string text, TextEdit? edit) =>
        edit is null ? text : text[..edit.Offset] + edit.Insert + text[(edit.Offset + edit.RemoveLength)..];

    [Fact]
    public void Commenting_the_selected_lines_keeps_indent_and_leaves_blank_lines_alone()
    {
        const string Text = "SELECT *\nWHERE {\n  ?s ?p ?o\n\n}\nLIMIT 5";
        var edit = EditorTools.ToggleComment(Text, Text.IndexOf("?s", StringComparison.Ordinal), 11, "SparqlQuery11");

        Assert.Equal("SELECT *\nWHERE {\n  # ?s ?p ?o\n\n# }\nLIMIT 5", Apply(Text, edit));
    }

    [Fact]
    public void A_caret_with_no_selection_comments_its_line_and_toggling_again_restores_the_text()
    {
        const string Text = "a\nb\nc";
        var commented = Apply(Text, EditorTools.ToggleComment(Text, 2, 0, "Turtle"));
        Assert.Equal("a\n# b\nc", commented);

        Assert.Equal(Text, Apply(commented, EditorTools.ToggleComment(commented, 3, 0, "Turtle")));
    }

    [Fact]
    public void Toggling_comments_the_whole_block_unless_every_line_is_already_commented()
    {
        const string Mixed = "# a\nb";
        Assert.Equal("# # a\n# b", Apply(Mixed, EditorTools.ToggleComment(Mixed, 0, Mixed.Length, "SparqlQuery11")));

        const string All = "# a\n  #b\n\n# c";
        Assert.Equal("a\n  b\n\nc", Apply(All, EditorTools.ToggleComment(All, 0, All.Length, "SparqlQuery11")));
    }

    [Fact]
    public void A_selection_ending_at_the_start_of_a_line_does_not_touch_that_line()
    {
        const string Text = "a\nb\nc";
        Assert.Equal("# a\n# b\nc", Apply(Text, EditorTools.ToggleComment(Text, 0, 4, "SparqlQuery11")));
    }

    [Fact]
    public void Explicit_uncomment_leaves_plain_lines_and_reports_no_change()
    {
        Assert.Null(EditorTools.ToggleComment("a\nb", 0, 3, "SparqlQuery11", comment: false));
        Assert.Equal("a\nb", Apply("# a\n# b", EditorTools.ToggleComment("# a\n# b", 0, 7, "SparqlQuery11", comment: false)));
    }

    [Fact]
    public void Rdf_xml_uses_xml_comments_and_rdf_json_has_none()
    {
        const string Text = "<a/>\n<b/>";
        var commented = Apply(Text, EditorTools.ToggleComment(Text, 0, Text.Length, "RdfXml"));
        Assert.Equal("<!-- <a/> -->\n<!-- <b/> -->", commented);
        Assert.Equal(Text, Apply(commented, EditorTools.ToggleComment(commented, 0, commented.Length, "RdfXml")));
        Assert.Null(EditorTools.ToggleComment("{}", 0, 2, "RdfJson"));
    }

    [Fact]
    public void Typing_a_question_mark_offers_the_variables_already_used_without_the_one_being_typed()
    {
        const string Text = "SELECT ?name ?age WHERE { ?person ?p ?name . FILTER(?";
        var offer = EditorTools.Complete(Text, Text.Length)!;

        Assert.Equal(Text.Length - 1, offer.ReplaceStart);
        Assert.Equal(1, offer.ReplaceLength);
        Assert.Equal(["?name", "?age", "?person", "?p"], offer.Items);
    }

    [Fact]
    public void A_partial_variable_narrows_the_list_and_never_offers_itself()
    {
        const string Text = "SELECT ?name ?nick ?age { ?s ?p ?na";
        Assert.Equal(["?name"], EditorTools.Complete(Text, Text.Length)!.Items);
        Assert.Equal(["?name"], EditorTools.Complete("SELECT ?name { ?s ?p ?n", 23)!.Items);
    }

    [Fact]
    public void Typing_an_angle_bracket_offers_the_iris_in_the_text()
    {
        const string Text = "PREFIX ex: <http://example.org/>\nSELECT * { <http://example.org/a> ?p <http://example.org/b> . ?s ?p <h";
        var offer = EditorTools.Complete(Text, Text.Length)!;

        Assert.Equal(["<http://example.org/>", "<http://example.org/a>", "<http://example.org/b>"], offer.Items);
        Assert.Equal(Text.Length - 2, offer.ReplaceStart);
    }

    [Fact]
    public void Letters_offer_keywords_declared_and_well_known_prefixes_only_in_sparql()
    {
        const string Text = "PREFIX ex: <http://example.org/>\nSELECT * WHERE { ?s ?p ?o } LIM";
        Assert.Equal(["LIMIT"], EditorTools.Complete(Text, Text.Length)!.Items);

        const string WithPrefix = "PREFIX example: <http://example.org/>\nSELECT * { ?s ?p exa";
        Assert.Contains("example:", EditorTools.Complete(WithPrefix, WithPrefix.Length)!.Items);
        Assert.Contains("rdfs:", EditorTools.Complete("SELECT * { ?s rd", 16)!.Items);
        Assert.Null(EditorTools.Complete("SEL", 3, isSparql: false));
        Assert.Null(EditorTools.Complete("S", 1));
        Assert.NotNull(EditorTools.Complete("S", 1, force: true));
        Assert.Equal("PREFIX rdfs: <http://www.w3.org/2000/01/rdf-schema#>", EditorTools.PrefixDeclaration("rdfs:"));
        Assert.Null(EditorTools.PrefixDeclaration("zzz:"));
    }

    [Fact]
    public void Nothing_is_offered_after_a_space_or_for_an_unknown_word()
    {
        Assert.Null(EditorTools.Complete("SELECT ", 7));
        Assert.Null(EditorTools.Complete("?x qqqq", 7));
        Assert.Null(EditorTools.Complete(string.Empty, 0));
    }
}
