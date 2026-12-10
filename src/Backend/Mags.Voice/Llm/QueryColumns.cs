namespace Mags.Voice.Llm;

/// <summary>
/// Which of a query's result columns is one call of a function that gives a name from the store (docs/crew-member-query.md "The Query"), read from
/// its SQL, since SQLite's metadata gives a computed column no origin. A small reader, not a parser: it splits the outer
/// select's result columns at their commas, outside brackets, strings, quoted names and comments, and takes a column as
/// such a call only when it is the function's name, its brackets and nothing after them but an alias, so that text built
/// around the call (<c>'at ' || place_named(…)</c>, <c>lower(place_named(…))</c>, <c>CASE … END</c>) is not one. Where it
/// can't tell a column apart, as with <c>*</c>, it takes none as a call, so that it errs towards refusing. It also finds
/// a bare column beside an aggregate with no <c>GROUP BY</c> in any of a query's selects (<see cref="BareColumnBesideFold"/>, #663).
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

        var columns = ResultColumns(tokens, select);
        if (columns.Any(IsStar))
        {
            return [];
        }

        return [.. columns.Select(c => IsCall(c, functions))];
    }

    /// <summary>
    /// The result columns of the select whose <c>SELECT</c> is at <paramref name="select"/>, split at its commas at its
    /// own depth, up to the word that ends them, the end of its brackets or the end.
    /// </summary>
    private static List<List<Token>> ResultColumns(List<Token> tokens, int select)
    {
        var depth = tokens[select].Depth;
        var i = select + 1;
        if (i < tokens.Count && tokens[i].Depth == depth && (tokens[i].Is("distinct") || tokens[i].Is("all")))
        {
            i++;
        }

        var columns = new List<List<Token>> { new() };
        for (; i < tokens.Count && tokens[i].Depth >= depth; i++)
        {
            var token = tokens[i];
            if (token.Depth == depth && ((token.Kind == TokenKind.Word && Ends.Contains(token.Text)) || token.Text == ";"))
            {
                break;
            }

            if (token.Depth == depth && token.Text == ",")
            {
                columns.Add([]);
                continue;
            }

            columns[^1].Add(token);
        }

        return columns;
    }

    /// <summary>
    /// A bare column, a view's column by its name alone (<c>ship</c>, <c>r.ship</c>, <c>*</c>), of a select that folds
    /// its rows into one with no <c>GROUP BY</c>, as the select writes it; null for none. Each select is read, the outer
    /// one and each in brackets, a common table expression's and a subquery's among them. One folds when it calls one of
    /// <paramref name="aggregates"/> at its own depth, other than as a window (<c>OVER</c> after it, or after its
    /// <c>FILTER</c>), and has no <c>GROUP BY</c> at its own depth. Then SQLite gives a bare column beside the call from
    /// any one row of all it folded (#663). One whose only such call is one <c>min</c> or <c>max</c> of one argument,
    /// written once or more, does not count, since SQLite then gives the bare columns from the row that holds the least
    /// or the most; nor does a <c>min</c> or <c>max</c> of several arguments, which is no aggregate. A column wrapped in
    /// anything, a function or a scalar subquery, is not bare.
    /// </summary>
    public static string? BareColumnBesideFold(string sql, IReadOnlySet<string> aggregates)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(aggregates);
        var tokens = Tokens(sql);
        for (var select = 0; select < tokens.Count; select++)
        {
            if (tokens[select].Is("select") && Folds(tokens, select, aggregates)
                && ResultColumns(tokens, select).FirstOrDefault(IsBare) is { } bare)
            {
                return string.Concat(Unaliased(bare).Select(t => t.Text));
            }
        }

        return null;
    }

    /// <summary>Whether the select whose <c>SELECT</c> is at <paramref name="select"/> folds its rows with no <c>GROUP BY</c>.</summary>
    private static bool Folds(List<Token> tokens, int select, IReadOnlySet<string> aggregates)
    {
        var depth = tokens[select].Depth;
        var calls = new HashSet<(string Name, string Arguments)>();
        var minOrMax = false;
        for (var i = select + 1; i < tokens.Count && tokens[i].Depth >= depth; i++)
        {
            var token = tokens[i];
            if (token.Depth != depth)
            {
                continue;
            }

            if (token.Is("group") && i + 1 < tokens.Count && tokens[i + 1].Depth == depth && tokens[i + 1].Is("by"))
            {
                return false;
            }

            if (token.Kind != TokenKind.Word || !aggregates.Contains(token.Text) || i + 1 >= tokens.Count || tokens[i + 1].Text != "(")
            {
                continue;
            }

            var close = Closing(tokens, i + 1);
            var after = close + 1;
            if (after + 1 < tokens.Count && tokens[after].Is("filter") && tokens[after + 1].Text == "(")
            {
                after = Closing(tokens, after + 1) + 1;
            }

            if (after < tokens.Count && tokens[after].Is("over"))
            {
                continue;
            }

            // A min or max of several arguments, its commas one bracket in, is SQLite's scalar function.
            var arguments = tokens.GetRange(i + 2, Math.Max(0, close - i - 2));
            var isMinOrMax = token.Is("min") || token.Is("max");
            if (isMinOrMax && arguments.Any(t => t.Depth == depth + 1 && t.Text == ","))
            {
                continue;
            }

            // SQLite takes the same call written twice, as in the result and the ORDER BY, as one.
            calls.Add((token.Text.ToLowerInvariant(), string.Join(' ', arguments.Select(t => t.Text))));
            minOrMax = isMinOrMax;
        }

        return calls.Count > 1 || (calls.Count == 1 && !minOrMax);
    }

    /// <summary>Where the bracket opened at <paramref name="open"/> closes: the next one back at its depth, or the end.</summary>
    private static int Closing(List<Token> tokens, int open)
    {
        var close = tokens.FindIndex(open + 1, t => t.Depth == tokens[open].Depth && t.Text == ")");
        return close < 0 ? tokens.Count : close;
    }

    /// <summary>Whether the column is a view's column by its name alone, with or without its table and an alias, or a <c>*</c>.</summary>
    private static bool IsBare(List<Token> column) =>
        Unaliased(column) switch
        {
            [var name] => IsName(name) || name.Text == "*",
            [var table, { Text: "." }, var name] => IsName(table) && (IsName(name) || name.Text == "*"),
            _ => false,
        };

    /// <summary>The column without its alias, with or without <c>AS</c>, where the alias follows a name alone.</summary>
    private static List<Token> Unaliased(List<Token> column) => column switch
    {
        [.., var word, _] when column.Count >= 3 && word.Is("as") => column[..^2],
        [_, var alias] when IsAlias(alias) => column[..^1],
        [_, { Text: "." }, _, var alias] when IsAlias(alias) => column[..^1],
        _ => column,
    };

    /// <summary>The words that stand for a value, never a column.</summary>
    private static readonly HashSet<string> Values = new(
        ["null", "true", "false", "current_date", "current_time", "current_timestamp"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the token names a column or a table: a bare word that is no number or value, or a name in double quotes, backticks or square brackets.</summary>
    private static bool IsName(Token token) =>
        token.Kind == TokenKind.Word ? !char.IsAsciiDigit(token.Text[0]) && !Values.Contains(token.Text)
        : token.Kind == TokenKind.Quoted && token.Text[0] != '\'';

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
