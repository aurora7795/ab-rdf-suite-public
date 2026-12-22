using System.Globalization;

namespace AbRdfSuite.Ariadne.Eql;

internal sealed record EqlToken(string Kind, string Text, int Line, int Column);

/// <summary>
/// Splits EQL into tokens. Keywords are all upper or all lower case, as in the legacy lexer; the longest match wins and
/// a keyword beats an identifier of the same length.
/// </summary>
internal static class EqlLexer
{
    private static readonly Dictionary<string, string> Keywords = BuildKeywords();

    public static List<EqlToken> Tokenize(string text)
    {
        var tokens = new List<EqlToken>();
        var line = 1;
        var column = 1;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\n')
            {
                line++;
                column = 1;
                i++;
                continue;
            }

            if (c is ' ' or '\t' or '\r')
            {
                column++;
                i++;
                continue;
            }

            var (kind, length) = Match(text, i);
            if (length == 0)
            {
                throw new EqlSyntaxException("Unexpected character", c.ToString(), line, column);
            }

            tokens.Add(new EqlToken(kind, text.Substring(i, length), line, column));
            i += length;
            column += length;
        }

        tokens.Add(new EqlToken("EOF", string.Empty, line, column));
        return tokens;
    }

    private static (string Kind, int Length) Match(string text, int start)
    {
        var c = text[start];
        if (c == '\'')
        {
            var close = text.IndexOf('\'', start + 1);
            return close < 0 ? ("", 0) : ("STRING", close - start + 1);
        }

        if (char.IsAsciiLetter(c))
        {
            if (string.CompareOrdinal(text, start, "http://", 0, 7) == 0 && start + 7 < text.Length && char.IsAsciiLetter(text[start + 7]))
            {
                var end = start + 8;
                while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] is '/' or '.' or '#' or '-' or '_'))
                {
                    end++;
                }

                return ("URL", end - start);
            }

            var idEnd = start + 1;
            while (idEnd < text.Length && char.IsAsciiLetterOrDigit(text[idEnd]))
            {
                idEnd++;
            }

            var best = ("ID", idEnd - start);
            foreach (var (lexeme, kind) in Keywords)
            {
                if (lexeme.Length >= best.Item2 && string.CompareOrdinal(text, start, lexeme, 0, lexeme.Length) == 0 && (lexeme.Length > best.Item2 || best.Item1 == "ID"))
                {
                    best = (kind, lexeme.Length);
                }
            }

            return best;
        }

        if (char.IsAsciiDigit(c) || (c == '-' && start + 1 < text.Length && char.IsAsciiDigit(text[start + 1])))
        {
            var end = start + 1;
            while (end < text.Length && char.IsAsciiDigit(text[end]))
            {
                end++;
            }

            var isFloat = false;
            if (end + 1 < text.Length && text[end] == '.' && char.IsAsciiDigit(text[end + 1]))
            {
                isFloat = true;
                end++;
                while (end < text.Length && char.IsAsciiDigit(text[end]))
                {
                    end++;
                }
            }

            if (end + 1 < text.Length && text[end] is 'e' or 'E' && char.IsAsciiDigit(text[end + 1]))
            {
                isFloat = true;
                end++;
                while (end < text.Length && char.IsAsciiDigit(text[end]))
                {
                    end++;
                }
            }

            return (isFloat ? "FLOAT" : "INT32", end - start);
        }

        return c is '+' or '-' or '*' or '/' or '%' or '=' or '<' or '>' or '(' or ')' or '{' or '}' or '.' or ';' or ',' or '@' or '#'
            ? (c.ToString(), 1)
            : ("", 0);
    }

    private static Dictionary<string, string> BuildKeywords()
    {
        var keywords = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string kind, params string[] lexemes)
        {
            foreach (var lexeme in lexemes)
            {
                keywords[lexeme.ToUpperInvariant()] = kind;
                keywords[lexeme.ToLowerInvariant()] = kind;
            }
        }

        string[] plain =
        [
            "BEGIN", "END", "TRANSACTION", "CREATE", "ALTER", "UPDATE", "DELETE", "SELECT", "TRANSACTION_START", "TRANSACTION_END",
            "COMMIT", "SET", "ROLLBACK", "ENTITY_TYPE", "ALIAS", "DIRECTIONAL_LINK_TYPE", "NON_DIRECTIONAL_LINK_TYPE", "ENTITY", "LINK",
            "LINK_TYPE", "LINKFROM", "LINKTO", "LINKDIRECTION", "ELASTICLINKFROM", "ELASTICLINKTO", "ELASTIC_LINK", "DIRECTIONAL",
            "DIRECTIONAL_LINK", "NON_DIRECTIONAL_LINK", "NON_DIRECTIONAL", "NEW_LINKNAME", "NEW_LINKFROM", "NEW_LINKTO", "TO",
            "ATTRIBUTE", "RENAMETO", "ADDATTRIBUTES", "DROPATTRIBUTES", "MODIFYATTRIBUTES", "ATTRIBUTEDATATYPECHANGE", "ADDDOMAIN",
            "DROPDOMAIN", "ADDRANGE", "DROPRANGE", "NETWORK", "ERROR", "WARNING", "AS", "QUERYAS", "SUBPROPERTYOF", "SUBCLASSOF",
            "YES", "NO", "DATE", "WHERE", "FROM", "IS", "WITHIN", "HOPS", "NAME_SPACE", "MODIFY_DIRECTIONALITY", "BETWEEN", "IN", "OR",
            "AND", "NOT", "LIKE", "SOUNDSLIKE", "STRING", "INTEGER", "DECIMAL", "FLOAT", "DOUBLE", "BOOLEAN", "DATETIME", "UID",
            "ALL_ENTITY_TYPES", "ALL_LINK_TYPES", "LIST",
        ];
        foreach (var word in plain)
        {
            Add(word, word);
        }

        Add("DESCRIBE", "DESC", "DESCRIBE");
        return keywords;
    }

    public static string Float(string lexeme) =>
        double.Parse(lexeme, NumberStyles.Float, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture);
}
