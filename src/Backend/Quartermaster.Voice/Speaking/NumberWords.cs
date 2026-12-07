using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Quartermaster.Voice.Speaking;

/// <summary>
/// Writes figures out in words before they are spoken, since the voice skips digits (ADR 0015 "Numbers reach the
/// voice in words"): <c>12,400</c> is "twelve thousand four hundred", <c>0.6</c> "zero point six", <c>3rd</c>
/// "third", and <c>45%</c> "forty five percent". British English, with "and" after the hundreds. The words of a figure
/// are written apart, never hyphenated, so that each is a word of the voice's lexicon.
/// </summary>
internal static partial class NumberWords
{
    private static readonly string[] Small =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve",
        "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen",
    ];

    private static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    private static readonly (long Size, string Name)[] Groups =
    [
        (1_000_000_000_000, "trillion"),
        (1_000_000_000, "billion"),
        (1_000_000, "million"),
        (1_000, "thousand"),
    ];

    /// <summary>The longest run of digits read as one number; a longer one is read digit by digit.</summary>
    private const int LongestNumber = 15;

    /// <summary>
    /// A figure: an optional minus where no word or digit is just before it, digits with or without thousands' commas,
    /// an optional decimal part, and an optional ordinal suffix or percent sign. Only 0 to 9 are digits here, since
    /// <c>\d</c> matches every Unicode digit, which the words below can't read.
    /// </summary>
    [GeneratedRegex(@"(?<minus>(?<![\p{L}\p{N}])-)?(?<whole>[0-9]{1,3}(?:,[0-9]{3})+|[0-9]+)(?:\.(?<fraction>[0-9]+))?(?<suffix>st|nd|rd|th|%)?", RegexOptions.CultureInvariant)]
    private static partial Regex Figure();

    /// <summary>
    /// The text with every figure in it written out in words, set apart by spaces, into one builder; a text with no
    /// figure is returned as it is. Each figure is read from the span of its match, whose shape the pattern fixes.
    /// </summary>
    public static string Write(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        StringBuilder? words = null;
        var copied = 0;
        foreach (var match in Figure().EnumerateMatches(text))
        {
            words ??= new StringBuilder(text.Length * 2);
            words.Append(text, copied, match.Index - copied);
            copied = match.Index + match.Length;
            WriteFigure(text.AsSpan(match.Index, match.Length), words);
        }

        return words is null ? text : words.Append(text, copied, text.Length - copied).ToString();
    }

    /// <summary>
    /// One figure, as <see cref="Figure"/> matched it: an optional minus, the whole part with any commas, an optional
    /// decimal part after a point, and an optional suffix.
    /// </summary>
    private static void WriteFigure(ReadOnlySpan<char> figure, StringBuilder words)
    {
        words.Append(' ');
        if (figure[0] == '-')
        {
            words.Append("minus ");
            figure = figure[1..];
        }

        var wholeEnd = figure.IndexOfAnyExcept(WholeCharacters);
        var whole = wholeEnd < 0 ? figure : figure[..wholeEnd];
        ReadOnlySpan<char> rest = wholeEnd < 0 ? [] : figure[wholeEnd..];
        var fraction = ReadOnlySpan<char>.Empty;
        if (rest.StartsWith('.'))
        {
            var fractionEnd = rest[1..].IndexOfAnyExceptInRange('0', '9');
            fraction = fractionEnd < 0 ? rest[1..] : rest[1..(fractionEnd + 1)];
            rest = rest[(1 + fraction.Length)..];
        }

        var start = words.Length;
        Digits(whole, words);
        if (rest is "st" or "nd" or "rd" or "th" && fraction.IsEmpty)
        {
            Ordinal(words, start);
        }

        if (!fraction.IsEmpty)
        {
            words.Append(" point");
            foreach (var digit in fraction)
            {
                words.Append(' ').Append(Small[digit - '0']);
            }
        }

        if (rest is "%")
        {
            words.Append(" percent");
        }

        words.Append(' ');
    }

    /// <summary>The characters of a figure's whole part: its digits and its thousands' commas.</summary>
    private static readonly SearchValues<char> WholeCharacters = SearchValues.Create("0123456789,");

    /// <summary>A whole number in words: "one hundred and five", "twelve thousand four hundred".</summary>
    public static string Whole(long number)
    {
        var words = new StringBuilder();
        Whole(number, words);
        return words.ToString();
    }

    private static void Whole(long number, StringBuilder words)
    {
        if (number < 0)
        {
            words.Append("minus ");
            Whole(-number, words);
            return;
        }

        if (number == 0)
        {
            words.Append(Small[0]);
            return;
        }

        var first = true;
        var rest = number;
        foreach (var (size, name) in Groups)
        {
            if (rest >= size)
            {
                Separate(words, ref first);
                Hundreds((int)(rest / size), words);
                words.Append(' ').Append(name);
                rest %= size;
            }
        }

        if (rest > 0)
        {
            // "one thousand and five": the British "and" before a last part under a hundred.
            Separate(words, ref first);
            if (rest < 100 && number >= 100)
            {
                words.Append("and ");
            }

            Hundreds((int)rest, words);
        }
    }

    private static void Separate(StringBuilder words, ref bool first)
    {
        if (!first)
        {
            words.Append(' ');
        }

        first = false;
    }

    /// <summary>The ordinal of a number in words: "three" is "third", "twenty one" is "twenty first".</summary>
    public static string Ordinal(string words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var ordinal = new StringBuilder(words, words.Length + 2);
        Ordinal(ordinal, 0);
        return ordinal.ToString();
    }

    /// <summary>Makes the last word of the number in words from <paramref name="start"/> its ordinal, in place.</summary>
    private static void Ordinal(StringBuilder words, int start)
    {
        var last = start;
        for (var i = words.Length - 1; i >= start; i--)
        {
            if (words[i] == ' ')
            {
                last = i + 1;
                break;
            }
        }

        var length = words.Length - last;
        if (Ending(words, last, length) is { } irregular)
        {
            words.Length = last;
            words.Append(irregular);
        }
        else if (length > 0 && words[^1] == 'y')
        {
            words.Length--;
            words.Append("ieth");
        }
        else
        {
            words.Append("th");
        }
    }

    /// <summary>The ordinal of a last word that is not made by a rule; null for one that is.</summary>
    private static string? Ending(StringBuilder words, int start, int length)
    {
        Span<char> word = stackalloc char[Math.Min(length, 16)];
        if (length > word.Length)
        {
            return null;
        }

        words.CopyTo(start, word, length);
        return word switch
        {
            "one" => "first",
            "two" => "second",
            "three" => "third",
            "five" => "fifth",
            "eight" => "eighth",
            "nine" => "ninth",
            "twelve" => "twelfth",
            _ => null,
        };
    }

    /// <summary>A whole part in words, its commas left out: "zero" for zeros alone, and digit by digit past <see cref="LongestNumber"/> digits.</summary>
    private static void Digits(ReadOnlySpan<char> whole, StringBuilder words)
    {
        var digits = whole.Length - whole.Count(',');
        var significant = digits - LeadingZeros(whole);
        if (significant == 0)
        {
            words.Append(Small[0]);
            return;
        }

        if (significant > LongestNumber)
        {
            var first = true;
            foreach (var digit in whole)
            {
                if (digit != ',')
                {
                    Separate(words, ref first);
                    words.Append(Small[digit - '0']);
                }
            }

            return;
        }

        Whole(long.Parse(whole, NumberStyles.AllowThousands, CultureInfo.InvariantCulture), words);
    }

    private static int LeadingZeros(ReadOnlySpan<char> whole)
    {
        var zeros = 0;
        foreach (var digit in whole)
        {
            if (digit == '0')
            {
                zeros++;
            }
            else if (digit != ',')
            {
                break;
            }
        }

        return zeros;
    }

    /// <summary>A number under a thousand: "four hundred and twelve", "twelve".</summary>
    private static void Hundreds(int number, StringBuilder words)
    {
        var hundreds = number / 100;
        var rest = number % 100;
        if (hundreds > 0)
        {
            words.Append(Small[hundreds]).Append(" hundred");
            if (rest == 0)
            {
                return;
            }

            words.Append(" and ");
        }

        if (rest == 0)
        {
            return;
        }

        if (rest < 20)
        {
            words.Append(Small[rest]);
        }
        else
        {
            words.Append(Tens[rest / 10]);
            if (rest % 10 != 0)
            {
                words.Append(' ').Append(Small[rest % 10]);
            }
        }
    }
}
