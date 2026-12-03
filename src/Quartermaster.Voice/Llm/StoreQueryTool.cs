using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Quartermaster.Store.Queries;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// One run of <c>query</c>: its result as the allow-list's JSON, the names in it for the number check, the note it was
/// refused with, or null, and how long it ran on the PC.
/// </summary>
public sealed record StoreQueryRun(string Sql, ReadOnlyMemory<byte> Json, IReadOnlyList<string> Names, string? Refused, TimeSpan Took);

/// <summary>
/// The <c>query</c> tool's runner (ADR 0025, proposed; the spike of #391): runs the LLM's SQL on the guarded connection,
/// and gives its result as a tool's result, at most <see cref="MostRows"/> rows and <see cref="MostBytes"/>, with the
/// count of all its rows. Each value is cleaned or rounded by its column's kind: a plain column by the kind of the
/// table's column it is read from (<see cref="StoreViews.Kinds"/>), and a computed one as a figure whose unit its name's
/// ending gives (<see cref="StoreViews.UnitOf"/>). A computed column that holds text, or whose name has no unit, or a
/// plain column of no kind, gives an error instead, so that every value leaves with its kind.
/// </summary>
/// <param name="ran">Given each run, for <c>measure-llm</c>, whose store is made up; the app passes none (DATA-19).</param>
public sealed class StoreQueryTool(QueryConnection connection, Action<StoreQueryRun>? ran = null)
{
    public const int MostRows = 20;
    public const int MostBytes = 8 * 1024;

    /// <summary>The most characters of SQL a query may hold, as the tool's schema's <c>maxLength</c> counts them.</summary>
    public const int MostSqlCharacters = 2 * 1024;

    /// <summary>Runs the SQL, and gives the result or the error the LLM is answered with.</summary>
    public StoreQueryRun Run(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var started = Stopwatch.GetTimestamp();
        StoreQueryRun result;
        try
        {
            var rows = connection.Run(sql, MostRows);
            result = Written(sql, rows, Stopwatch.GetElapsedTime(started));
        }
        catch (QueryRefusedException e)
        {
            result = Error(sql, e.Message, Stopwatch.GetElapsedTime(started));
        }

        ran?.Invoke(result);
        return result;
    }

    private static StoreQueryRun Error(string sql, string note, TimeSpan took) =>
        new(sql, JsonSerializer.SerializeToUtf8Bytes(new ToolError(note), LlmJson.Default.ToolError), [], note, took);

    private static StoreQueryRun Written(string sql, QueryRows rows, TimeSpan took)
    {
        var kinds = new StoreColumn[rows.Columns.Count];
        for (var i = 0; i < kinds.Length; i++)
        {
            var column = rows.Columns[i];
            if (column.Origin is { } origin)
            {
                if (!StoreViews.Kinds.TryGetValue($"{origin.Database}.{origin.Table}.{origin.Column}", out var kind))
                {
                    return Error(sql, $"the column {column.Name} has no kind: select it as the view gives it", took);
                }

                kinds[i] = kind;
            }
            else if (StoreViews.UnitOf(column.Name) is { } unit)
            {
                kinds[i] = new StoreColumn(StoreKind.Figure, unit);
            }
            else
            {
                return Error(sql, $"the computed column {column.Name} has no unit: name it with an ending such as _auec, _per_hour, _hours, _share, _km, _count, _scu, _hp or _per_second", took);
            }
        }

        var cleaned = new List<string?[]>();
        foreach (var row in rows.Rows)
        {
            var values = new string?[row.Length];
            for (var i = 0; i < row.Length; i++)
            {
                if (Clean(row[i], kinds[i], rows.Columns[i].Origin is null) is not { } value)
                {
                    if (row[i] is not null)
                    {
                        return Error(sql, $"the computed column {rows.Columns[i].Name} gave text: a computed column may hold only a figure", took);
                    }

                    continue;
                }

                values[i] = value;
            }

            cleaned.Add(values);
        }

        // Rows are left out from the end until the result fits its bound.
        for (var kept = cleaned.Count; kept >= 0; kept--)
        {
            var json = Json(rows.Columns, cleaned, kept, rows.Count);
            if (json.Length <= MostBytes)
            {
                // The names of the rows sent, and only those, are kept for the number check.
                var names = cleaned.Take(kept)
                    .SelectMany(row => row.Where((value, i) => kinds[i].Kind == StoreKind.Name && value is { Length: > 0 }))
                    .OfType<string>()
                    .ToList();
                return new StoreQueryRun(sql, json, names, null, took);
            }
        }

        return Error(sql, "the result is too large", took);
    }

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
                return kind.Kind == StoreKind.Figure && computed ? null : SpokenText.Name(text);
        }

        var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        return kind.Kind switch
        {
            StoreKind.Figure => kind.Unit switch
            {
                StoreUnit.Aeuc or StoreUnit.Number => Figures.Aeuc(number),
                StoreUnit.Hours => Figures.Hours(number),
                StoreUnit.Share => Figures.Share(number),
                StoreUnit.Kilometres => Figures.Kilometres(number * 1000),
                _ => Figures.Count((long)Math.Round(number, MidpointRounding.AwayFromZero)),
            },
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };
    }

    /// <summary>The result as JSON: its columns, the first <paramref name="kept"/> rows, the count of all, and how many more there are.</summary>
    private static byte[] Json(IReadOnlyList<QueryColumn> columns, List<string?[]> rows, int kept, int count)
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

            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }
}
