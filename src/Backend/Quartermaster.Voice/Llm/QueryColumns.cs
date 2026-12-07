namespace Quartermaster.Voice.Llm;

/// <summary>
/// Which of a query's result columns is one call of a function that gives a name from the store (ADR 0036), read from
/// its SQL, since SQLite's metadata gives a computed column no origin. A small reader, not a parser: it splits the outer
/// select's result columns at their commas, outside brackets, strings, quoted names and comments, and takes a column as
/// such a call only when it is the function's name, its brackets and nothing after them but an alias, so that text built
/// around the call (<c>'at ' || place_named(…)</c>, <c>lower(place_named(…))</c>, <c>CASE … END</c>) is not one. Where it
/// can't tell a column apart, as with <c>*</c>, it takes none as a call, so that it errs towards refusing.
/// </summary>
internal static class QueryColumns
{
    /// <summary>The words that end the outer select's result columns.</summary>
    private static readonly HashSet<string> Ends = new(
        ["from", "where", "group", "having", "window", "order", "limit"], StringComparer.OrdinalIgnoreCase);

    /// <summary>The words that may follow an expression as an operator, never as an alias without <c>AS</c>.</summary>
    private static readonly HashSet<string> NotAliases = new(
        ["isnull", "notnull", "collate", "escape", "is", "not", "and", "or", "in", "like", "glob", "between", "match", "regexp", "filter", "over"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// For each of the outer select's result columns, whether it is one call of one of <paramref name="functions"/>;
    /// none when there are no such functions, no outer select, or a column is <c>*</c> or <c>t.*</c>.
    /// </summary>
    public static IReadOnlyList<bool> NameCalls(string sql, IReadOnlySet<string> functions)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(functions);
        if (functions.Count == 0)
        {
            return [];
        }

        var tokens = Tokens(sql);
        var select = tokens.FindIndex(t => t.Depth == 0 && t.Is("select"));
        if (select < 0)
        {
            return [];
        }

        var i = select + 1;
        if (i < tokens.Count && tokens[i].Depth == 0 && (tokens[i].Is("distinct") || tokens[i].Is("all")))
        {
            i++;
        }

        var columns = new List<List<Token>> { new() };
        for (; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Depth == 0 && ((token.Kind == TokenKind.Word && Ends.Contains(token.Text)) || token.Text == ";"))
            {
                break;
            }

            if (token.Depth == 0 && token.Text == ",")
            {
                columns.Add([]);
                continue;
            }

            columns[^1].Add(token);
        }

        if (columns.Any(IsStar))
        {
            return [];
        }

        return [.. columns.Select(c => IsCall(c, functions))];
    }

    /// <summary>Whether the column is <c>*</c> or <c>t.*</c>, which stands for columns of its own.</summary>
    private static bool IsStar(List<Token> column) =>
        column.Count > 0 && column[^1].Text == "*" && (column.Count == 1 || (column.Count >= 3 && column[^2].Text == "."));

    /// <summary>Whether the column is a call of one of the functions, with nothing after its brackets but an alias.</summary>
    private static bool IsCall(List<Token> column, IReadOnlySet<string> functions)
    {
        if (column.Count < 3 || column[0].Kind != TokenKind.Word || !functions.Contains(column[0].Text) || column[1].Text != "(")
        {
            return false;
        }

        // The bracket that closes the call: the next one back at the call's own depth.
        var close = column.FindIndex(2, t => t.Depth == column[0].Depth && t.Text == ")");
        if (close < 0)
        {
            return false;
        }

        var after = column.Skip(close + 1).ToList();
        return after switch
        {
            [] => true,
            [var alias] => IsAlias(alias),
            [var word, var alias] => word.Is("as") && IsAlias(alias),
            _ => false,
        };
    }

    private static bool IsAlias(Token token) =>
        token.Kind == TokenKind.Quoted || (token.Kind == TokenKind.Word && !NotAliases.Contains(token.Text) && !char.IsAsciiDigit(token.Text[0]));

    private enum TokenKind
    {
        /// <summary>A bare word: a name, a keyword or a number.</summary>
        Word,

        /// <summary>A quoted name or a string.</summary>
        Quoted,

        /// <summary>Any other character, or <c>||</c>.</summary>
        Symbol,
    }

    /// <param name="Depth">How deep in brackets it stands: 0 is the outer select; a bracket stands at the depth outside it.</param>
    private sealed record Token(TokenKind Kind, string Text, int Depth)
    {
        public bool Is(string word) => Kind == TokenKind.Word && Text.Equals(word, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The SQL's tokens, without white space and comments, as SQLite's tokenizer splits them.</summary>
    private static List<Token> Tokens(string sql)
    {
        var tokens = new List<Token>();
        var depth = 0;
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '-' && At(sql, i + 1) == '-')
            {
                i = sql.IndexOf('\n', i) is var end and >= 0 ? end + 1 : sql.Length;
            }
            else if (c == '/' && At(sql, i + 1) == '*')
            {
                i = sql.IndexOf("*/", i + 2, StringComparison.Ordinal) is var end and >= 0 ? end + 2 : sql.Length;
            }
            else if (c is '\'' or '"' or '`')
            {
                var end = Quoted(sql, i, c);
                tokens.Add(new Token(TokenKind.Quoted, sql[i..end], depth));
                i = end;
            }
            else if (c == '[')
            {
                var end = sql.IndexOf(']', i + 1) is var close and >= 0 ? close + 1 : sql.Length;
                tokens.Add(new Token(TokenKind.Quoted, sql[i..end], depth));
                i = end;
            }
            else if (IsWordCharacter(c))
            {
                var start = i;
                while (i < sql.Length && IsWordCharacter(sql[i]))
                {
                    i++;
                }

                tokens.Add(new Token(TokenKind.Word, sql[start..i], depth));
            }
            else if (c == '|' && At(sql, i + 1) == '|')
            {
                tokens.Add(new Token(TokenKind.Symbol, "||", depth));
                i += 2;
            }
            else
            {
                if (c == ')')
                {
                    depth--;
                }

                tokens.Add(new Token(TokenKind.Symbol, c.ToString(), depth));
                if (c == '(')
                {
                    depth++;
                }

                i++;
            }
        }

        return tokens;
    }

    /// <summary>Where a quoted text or name ends, past its closing quote, a doubled quote standing for one.</summary>
    private static int Quoted(string sql, int open, char quote)
    {
        var i = open + 1;
        while (i < sql.Length)
        {
            if (sql[i] == quote)
            {
                if (At(sql, i + 1) != quote)
                {
                    return i + 1;
                }

                i++;
            }

            i++;
        }

        return sql.Length;
    }

    private static char At(string text, int index) => index < text.Length ? text[index] : '\0';

    // SQLite takes any character past ASCII as part of a name.
    private static bool IsWordCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '$' || c > '\x7f';
}
