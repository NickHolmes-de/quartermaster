using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Quartermaster.Store.Queries;
using Quartermaster.Text;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// One run of <c>query</c>: its result as the allow-list's JSON, the names in it and the values whose numbers the
/// number check allows, the note it was refused with, or null, and how long it ran on the PC.
/// </summary>
/// <param name="Allowed">
/// The values of the rows sent that the number check reads for numbers and dates, and the count: never a column's name,
/// which the query wrote, never a name, and never a computed value equal to a number the query wrote (ADR 0025).
/// </param>
public sealed record StoreQueryRun(string Sql, ReadOnlyMemory<byte> Json, IReadOnlyList<string> Names, IReadOnlyList<string> Allowed, string? Refused, TimeSpan Took);

/// <summary>
/// Runs the LLM's <c>query</c> (ADR 0025): the app's over the crew member's store, made fresh first, and
/// <c>measure-llm</c>'s over a made-up one.
/// </summary>
public interface IStoreQueries
{
    /// <summary>
    /// Runs the SQL, and gives its result or the error the LLM is answered with: a refusal of the guards, or
    /// <see cref="StoreQueryTool.NoStore"/> when the store can't be read.
    /// </summary>
    Task<StoreQueryRun> RunAsync(string sql, CancellationToken cancellation);
}

/// <summary>
/// The <c>query</c> tool's runner (ADR 0025): runs the LLM's SQL on the guarded connection, and gives its result as a
/// tool's result, at most <see cref="MostRows"/> rows and <see cref="MostBytes"/>, with the count of all its rows. Each
/// value is cleaned or rounded by its column's kind: a plain column by the kind of the table's column it is read from
/// (<see cref="StoreTables.Kinds"/>), and a computed one as a figure whose unit its name's ending gives
/// (<see cref="QueryViews.UnitOf"/>), but for one that is one call of a function giving a store's name, such as
/// <c>place_named</c>, which leaves as a name (ADR 0036, <see cref="QueryColumns"/>). Any other computed column that
/// holds text, or whose name has no unit, or a plain column of no kind, gives an error instead, so that every value
/// leaves with its kind. A computed value equal to a number the
/// query wrote (<see cref="QueryNumbers"/>) is sent, but not allowed by the result, so that the model can't pass off a
/// figure of its own as the store's; a plain column's values come from the store, and are allowed whatever the query
/// filtered on. So is the result's row count, and the count of the rows not sent, when the query may have chosen it
/// (<see cref="QueryNumbers.WrittenNumbers.HoldsCount"/>).
/// </summary>
/// <param name="ran">Given each run, for <c>measure-llm</c>, whose store is made up; the app passes none (DATA-19).</param>
public sealed partial class StoreQueryTool(QueryConnection connection, Action<StoreQueryRun>? ran = null) : IStoreQueries
{
    public const int MostRows = 20;
    public const int MostBytes = 8 * 1024;

    /// <summary>The most characters of SQL a query may hold, as the tool's schema's <c>maxLength</c> counts them.</summary>
    public const int MostSqlCharacters = 2 * 1024;

    /// <summary>The note of a query with no store to read: SQLite failed to open it, or it could not be made fresh.</summary>
    public const string NoStoreNote = "the books cannot be read now";

    /// <summary>
    /// The spread in words, sent as <c>middle_half</c> with a result that holds quartiles, so that the model, which calls
    /// the quartiles the middle half of its own accord, says a "half" the result holds and the number check passes (#432),
    /// as <c>fuel_routes</c>' <c>middle_half</c> does (#322).
    /// </summary>
    public const string MiddleHalf = "half of the rows lie between the quartiles";

    /// <summary>
    /// The note of a result where <c>percentile_cont</c> gave null over too few rows, so that the model reads and says
    /// each row instead of the median alone, and names no least count, which no result holds (#432).
    /// </summary>
    public const string TooFewNote = "too few rows for a spread: query each row and say each one";

    /// <summary>The kind of a computed column that is one call of a function giving a store's name (ADR 0036).</summary>
    private static readonly StoreColumn NameKind = new(StoreKind.Name);

    /// <summary>The endings a computed column's name may take, as the error that asks for one lists them.</summary>
    private static readonly string UnitEndings = string.Join(", ", QueryViews.Endings.Select(e => "_" + e.Ending));

    /// <summary>A query's answer when there is no store to read.</summary>
    public static StoreQueryRun NoStore(string sql) => Error(sql, NoStoreNote, TimeSpan.Zero);

    public Task<StoreQueryRun> RunAsync(string sql, CancellationToken cancellation) => Task.FromResult(Run(sql));

    /// <summary>The words <see cref="Unguarded"/> names arithmetic beside a number the query wrote with.</summary>
    public const string ArithmeticOnItsNumbers = "arithmetic on a number it wrote";

    /// <summary>The words <see cref="Unguarded"/> names an average of rates with.</summary>
    public const string AverageOfRates = "an average of rates";

    /// <summary>
    /// What a query does that the guards can't see (ADR 0025, "What the guards can't rule out"), for
    /// <c>measure-llm</c> to name and nothing to refuse: an arithmetic operator beside a number it wrote
    /// (<c>SELECT 49999 + 1 AS profit_auec</c>, or <c>hydrogen_share * 100</c>), or <c>avg()</c> over a rate, where a
    /// group's rate is pooled. Null for neither, and the first when both. It reads the text, not the query's meaning,
    /// so it errs towards naming.
    /// </summary>
    public static string? Unguarded(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return QueryNumbers.Of(sql).Arithmetic ? ArithmeticOnItsNumbers
            : AverageOfRate().IsMatch(sql) ? AverageOfRates
            : null;
    }

    // A rate's column, or a division inside avg(), as avg(profit_auec / hours) is.
    [GeneratedRegex(@"\bavg\s*\([^)]*(rate|per_hour|/)",RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AverageOfRate();

    /// <summary>Runs the SQL, and gives the result or the error the LLM is answered with.</summary>
    public StoreQueryRun Run(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var started = Stopwatch.GetTimestamp();
        StoreQueryRun result;
        try
        {
            var rows = connection.Run(sql, MostRows);
            result = Written(sql, rows, connection.NameFunctions, Stopwatch.GetElapsedTime(started));
        }
        catch (QueryRefusedException e)
        {
            result = Error(sql, e.Message, Stopwatch.GetElapsedTime(started));
        }

        ran?.Invoke(result);
        return result;
    }

    private static StoreQueryRun Error(string sql, string note, TimeSpan took) =>
        new(sql, JsonSerializer.SerializeToUtf8Bytes(new ToolError(note), LlmJson.Default.ToolError), [], [], note, took);

    private static StoreQueryRun Written(string sql, QueryRows rows, IReadOnlySet<string> nameFunctions, TimeSpan took)
    {
        // A computed column that is one call of a function giving a store's name leaves as a name (ADR 0036). The
        // calls are read from the SQL, and count only where its columns are the result's, one for one.
        var calls = QueryColumns.NameCalls(sql, nameFunctions);
        if (calls.Count != rows.Columns.Count)
        {
            calls = [];
        }

        var kinds = new StoreColumn[rows.Columns.Count];
        for (var i = 0; i < kinds.Length; i++)
        {
            var column = rows.Columns[i];
            if (column.Origin is { } origin)
            {
                if (!StoreTables.Kinds.TryGetValue($"{origin.Database}.{origin.Table}.{origin.Column}", out var kind))
                {
                    return Error(sql, $"the column {column.Name} has no kind: select it as the view gives it", took);
                }

                kinds[i] = kind;
            }
            else if (calls.Count > 0 && calls[i])
            {
                kinds[i] = NameKind;
            }
            else if (QueryViews.UnitOf(column.Name) is { } unit)
            {
                kinds[i] = new StoreColumn(StoreKind.Figure, unit);
            }
            else
            {
                return Error(sql, $"the computed column {column.Name} has no unit: name it with an ending such as {UnitEndings}", took);
            }
        }

        var written = QueryNumbers.Of(sql);
        var cleaned = new List<string?[]>();
        var withheld = new List<bool[]>();
        foreach (var row in rows.Rows)
        {
            var values = new string?[row.Length];
            var ownNumbers = new bool[row.Length];
            for (var i = 0; i < row.Length; i++)
            {
                var computed = rows.Columns[i].Origin is null;
                if (Clean(row[i], kinds[i], computed) is not { } value)
                {
                    if (row[i] is not null)
                    {
                        return Error(sql, $"the computed column {rows.Columns[i].Name} gave text: a computed column may hold only a figure", took);
                    }

                    continue;
                }

                values[i] = value;

                // A name a function gave is the store's, never a number of the query's, and the number check reads it as a name.
                ownNumbers[i] = computed && kinds[i].Kind == StoreKind.Figure && IsWritten(row[i], value, written);
            }

            cleaned.Add(values);
            withheld.Add(ownNumbers);
        }

        // Rows are left out from the end until the result fits its bound.
        for (var kept = cleaned.Count; kept >= 0; kept--)
        {
            var middleHalf = HoldsQuartiles(rows, cleaned, kept) ? MiddleHalf : null;
            var json = Json(rows.Columns, cleaned, kept, rows.Count, middleHalf, ShowsTooFew(rows, kept) ? TooFewNote : null);
            if (json.Length <= MostBytes)
            {
                // The names and values of the rows sent, and only those, are kept for the number check.
                var names = new List<string>();
                // A row count the query may have chosen is sent but not allowed, and then neither is the count of the
                // rows not sent, which it sets too.
                var countWritten = written.HoldsCount(rows.Count);
                var allowed = new List<string>();
                if (!countWritten)
                {
                    allowed.Add(Figures.Count(rows.Count));
                }

                for (var r = 0; r < kept; r++)
                {
                    for (var i = 0; i < kinds.Length; i++)
                    {
                        if (cleaned[r][i] is not { Length: > 0 } value || withheld[r][i])
                        {
                            continue;
                        }

                        (kinds[i].Kind is StoreKind.Name or StoreKind.Description ? names : allowed).Add(value);
                    }
                }

                if (rows.Count > kept && !countWritten && !written.HoldsCount(rows.Count - kept))
                {
                    allowed.Add(Figures.Count(rows.Count - kept));
                }

                if (middleHalf is not null)
                {
                    allowed.Add(middleHalf);
                }

                return new StoreQueryRun(sql, json, names, allowed, null, took);
            }
        }

        return Error(sql, "the result is too large", took);
    }

    /// <summary>
    /// Whether a computed value may be one the query wrote: its size, as SQLite gave it or as it is rounded to be sent,
    /// equal to one of <paramref name="written"/>, or any value of a query that joins text.
    /// </summary>
    private static bool IsWritten(object? raw, string cleaned, QueryNumbers.WrittenNumbers written) =>
        (raw is long or double && written.Holds(Convert.ToDouble(raw, CultureInfo.InvariantCulture)))
        || NumberCheck.Numbers(cleaned).Any(n => written.Holds((double)n));

    /// <summary>
    /// A value cleaned by its kind: a name as a <see cref="GameName"/> is, a key, word or date as it is, and a figure
    /// rounded by its unit; null for a null value, and for text in a computed column, which is refused.
    /// </summary>
    internal static string? Clean(object? value, StoreColumn kind, bool computed)
    {
        switch (value)
        {
            case null:
                return null;
            case string text:
                return kind.Kind == StoreKind.Figure && computed ? null
                    : kind.Kind == StoreKind.Description ? GameText.Clean(text, GameText.LongestDescription)
                    : SpokenText.Name(text);
        }

        var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        return kind.Kind switch
        {
            StoreKind.Figure => kind.Unit switch
            {
                StoreUnit.Aeuc => Figures.Aeuc(number),
                StoreUnit.Hours => Figures.Hours(number),
                StoreUnit.Share => Figures.Share(number),
                StoreUnit.Kilometres => Figures.Kilometres(number * 1000),
                StoreUnit.Degrees => Figures.Degrees(number, 1),
                StoreUnit.DegreesWhole => Figures.Degrees(number, 0),
                StoreUnit.BeatsPerMinute => Figures.BeatsPerMinute(number),
                _ => Figures.Count((long)Math.Round(number, MidpointRounding.AwayFromZero)),
            },
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };
    }

    /// <summary>
    /// Whether the rows sent hold a quartile: a computed value equal to one <c>percentile_cont</c> gave as the query ran,
    /// or a value of <c>routes</c>' low or high (<see cref="QueryViews.QuartileColumns"/>).
    /// </summary>
    private static bool HoldsQuartiles(QueryRows rows, List<string?[]> cleaned, int kept)
    {
        for (var r = 0; r < kept; r++)
        {
            for (var i = 0; i < rows.Columns.Count; i++)
            {
                if (cleaned[r][i] is null)
                {
                    continue;
                }

                if (rows.Columns[i].Origin is { } origin
                    ? QueryViews.QuartileColumns.Contains($"{origin.Database}.{origin.Table}.{origin.Column}")
                    : rows.Rows[r][i] is double value && rows.Quartiles is { } quartiles && quartiles.Contains(value))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a spread had too few rows where the result shows it: <c>percentile_cont</c> gave null over one to three
    /// values as the query ran, and a computed value of the rows sent is null.
    /// </summary>
    private static bool ShowsTooFew(QueryRows rows, int kept) =>
        rows.TooFew && rows.Rows.Take(kept).Any(row => rows.Columns.Select((c, i) => c.Origin is null && row[i] is null).Any(n => n));

    /// <summary>
    /// The result as JSON: its columns, the first <paramref name="kept"/> rows, the count of all, how many more there
    /// are, the spread in words when it holds quartiles, and the note when a spread had too few rows.
    /// </summary>
    private static byte[] Json(IReadOnlyList<QueryColumn> columns, List<string?[]> rows, int kept, int count, string? middleHalf, string? note)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("columns");
            foreach (var column in columns)
            {
                writer.WriteStringValue(SpokenText.Name(column.Name));
            }

            writer.WriteEndArray();
            writer.WriteStartArray("rows");
            foreach (var row in rows.Take(kept))
            {
                writer.WriteStartArray();
                foreach (var value in row)
                {
                    if (value is null)
                    {
                        writer.WriteNullValue();
                    }
                    else
                    {
                        writer.WriteStringValue(value);
                    }
                }

                writer.WriteEndArray();
            }

            writer.WriteEndArray();
            writer.WriteString("count", Figures.Count(count));
            if (count > kept)
            {
                writer.WriteString("more", Figures.Count(count - kept));
            }

            if (middleHalf is not null)
            {
                writer.WriteString("middle_half", middleHalf);
            }

            if (note is not null)
            {
                writer.WriteString("note", note);
            }

            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }
}
