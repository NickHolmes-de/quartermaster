using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// The numbers a query's SQL writes itself (ADR 0025, CLOUD-10), so that a computed column's value equal to one is not
/// allowed by its result: <c>SELECT 50000 AS profit_auec</c> passes no figure the model worked out. A small reader, not
/// a parser: it skips the comments and the bare names (<c>t1</c>), and reads every number literal, decimal with its
/// fraction, exponent and digit separators (<c>50_000</c>, <c>5e4</c>) or hexadecimal (<c>0xC350</c>), and every number
/// in a string, a quoted name or a blob's text (<c>X'3530303030'</c> is <c>'50000'</c>), since SQLite turns a text's
/// leading number into a value (<c>CAST('50000' AS INTEGER)</c>). A date or month in the tools' form in a string counts
/// as its year alone, the only part of it SQLite turns into a value, so that a count of 3 filtered on
/// <c>'2026-12-03'</c> is still allowed. Each is kept by its size, without its sign, since a minus before it is the
/// query's arithmetic. A query that joins text with <c>||</c> outside its strings and comments can build a number from
/// pieces (<c>CAST('5' || '0000' AS INTEGER)</c>), so its <see cref="WrittenNumbers.Joins"/> withholds every computed
/// value.
/// </summary>
internal static partial class QueryNumbers
{
    /// <summary>The numbers a query writes, by size, and whether it joins text, which withholds every computed value.</summary>
    internal sealed record WrittenNumbers(HashSet<double> Sizes, bool Joins)
    {
        /// <summary>Whether a computed value of this size may be one the query wrote.</summary>
        public bool Holds(double value) => Joins || Sizes.Contains(Math.Abs(value));
    }

    /// <summary>A number in text, as SQLite reads a text's leading number: digits, a fraction and an exponent.</summary>
    [GeneratedRegex(@"(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+\-]?[0-9]+)?", RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    /// <summary>A date or month in the tools' form, standing alone, as <see cref="NumberCheck"/> reads one.</summary>
    [GeneratedRegex(@"(?<![0-9-])([0-9]{4})-[0-9]{2}(?:-[0-9]{2})?(?![0-9]|-[0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex DateOrMonth();

    /// <summary>The size of every number the SQL writes, outside its comments, and whether it joins text with <c>||</c>.</summary>
    public static WrittenNumbers Of(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var numbers = new HashSet<double>();
        var joins = false;
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (c == '|' && At(sql, i + 1) == '|')
            {
                joins = true;
                i += 2;
            }
            else if (c == '-' && At(sql, i + 1) == '-')
            {
                i = sql.IndexOf('\n', i) is var end and >= 0 ? end + 1 : sql.Length;
            }
            else if (c == '/' && At(sql, i + 1) == '*')
            {
                i = sql.IndexOf("*/", i + 2, StringComparison.Ordinal) is var end and >= 0 ? end + 2 : sql.Length;
            }
            else if (c is 'x' or 'X' && At(sql, i + 1) == '\'' && (i == 0 || !IsNameCharacter(sql[i - 1])))
            {
                i = Quoted(sql, i + 1, '\'', out var hex);
                InText(Blob(hex), numbers);
            }
            else if (c is '\'' or '"' or '`')
            {
                i = Quoted(sql, i, c, out var text);
                InText(text, numbers);
            }
            else if (c == '[')
            {
                var end = sql.IndexOf(']', i + 1) is var close and >= 0 ? close : sql.Length;
                InText(sql[(i + 1)..end], numbers);
                i = Math.Min(end + 1, sql.Length);
            }
            else if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(At(sql, i + 1))))
            {
                i = Literal(sql, i, numbers);
            }
            else if (IsNameCharacter(c))
            {
                // A bare name, digits and all: t1 holds no number.
                while (i < sql.Length && IsNameCharacter(sql[i]))
                {
                    i++;
                }
            }
            else
            {
                i++;
            }
        }

        return new WrittenNumbers(numbers, joins);
    }

    private static char At(string text, int index) => index < text.Length ? text[index] : '\0';

    private static bool IsNameCharacter(char c) => char.IsLetterOrDigit(c) || c is '_' or '$';

    /// <summary>A quoted text from its opening quote, a doubled quote standing for one; returns where it ends.</summary>
    private static int Quoted(string sql, int open, char quote, out string text)
    {
        var builder = new StringBuilder();
        var i = open + 1;
        while (i < sql.Length)
        {
            if (sql[i] == quote)
            {
                if (At(sql, i + 1) != quote)
                {
                    text = builder.ToString();
                    return i + 1;
                }

                i++;
            }

            builder.Append(sql[i]);
            i++;
        }

        text = builder.ToString();
        return sql.Length;
    }

    /// <summary>A blob's hexadecimal digits as the text SQLite would read them as, each pair one byte of UTF-8.</summary>
    private static string Blob(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (var b = 0; b < bytes.Length; b++)
        {
            if (!byte.TryParse(hex.AsSpan(b * 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out bytes[b]))
            {
                return string.Empty;
            }
        }

        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>The numbers in a text: each date or month as its year, and every other number.</summary>
    private static void InText(string text, HashSet<double> numbers)
    {
        foreach (Match date in DateOrMonth().Matches(text))
        {
            numbers.Add(double.Parse(date.Groups[1].ValueSpan, CultureInfo.InvariantCulture));
        }

        foreach (Match number in Number().Matches(DateOrMonth().Replace(text, " ")))
        {
            Add(number.Value, numbers);
        }
    }

    /// <summary>A number literal of the SQL from its first character; returns where it ends.</summary>
    private static int Literal(string sql, int start, HashSet<double> numbers)
    {
        var i = start;
        if (sql[i] == '0' && At(sql, i + 1) is 'x' or 'X')
        {
            i += 2;
            var hex = new StringBuilder();
            while (i < sql.Length && (char.IsAsciiHexDigit(sql[i]) || sql[i] == '_'))
            {
                if (sql[i] != '_')
                {
                    hex.Append(sql[i]);
                }

                i++;
            }

            if (ulong.TryParse(hex.ToString(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
            {
                // SQLite reads a hexadecimal literal as a 64-bit two's complement integer.
                numbers.Add(Math.Abs((double)unchecked((long)value)));
            }

            return i;
        }

        var written = new StringBuilder();
        while (i < sql.Length && (char.IsAsciiDigit(sql[i]) || sql[i] is '_' or '.'
            || (sql[i] is 'e' or 'E' && (char.IsAsciiDigit(At(sql, i + 1)) || (At(sql, i + 1) is '+' or '-' && char.IsAsciiDigit(At(sql, i + 2)))))
            || (sql[i] is '+' or '-' && written.Length > 0 && written[^1] is 'e' or 'E')))
        {
            if (sql[i] != '_')
            {
                written.Append(sql[i]);
            }

            i++;
        }

        Add(written.ToString(), numbers);
        return i;
    }

    private static void Add(string written, HashSet<double> numbers)
    {
        if (double.TryParse(written, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value))
        {
            numbers.Add(Math.Abs(value));
        }
    }
}
