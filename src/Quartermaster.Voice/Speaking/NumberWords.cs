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

    /// <summary>The text with every figure in it written out in words, set apart by spaces.</summary>
    public static string Write(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Figure().Replace(text, match =>
        {
            var words = new StringBuilder(" ");
            if (match.Groups["minus"].Success)
            {
                words.Append("minus ");
            }

            var whole = match.Groups["whole"].Value.Replace(",", string.Empty, StringComparison.Ordinal);
            var suffix = match.Groups["suffix"].Value;
            var spokenWhole = Digits(whole);
            if (suffix is "st" or "nd" or "rd" or "th" && !match.Groups["fraction"].Success)
            {
                spokenWhole = Ordinal(spokenWhole);
            }

            words.Append(spokenWhole);
            if (match.Groups["fraction"].Success)
            {
                words.Append(" point");
                foreach (var digit in match.Groups["fraction"].Value)
                {
                    words.Append(' ').Append(Small[digit - '0']);
                }
            }

            if (suffix == "%")
            {
                words.Append(" percent");
            }

            return words.Append(' ').ToString();
        });
    }

    /// <summary>A whole number in words: "one hundred and five", "twelve thousand four hundred".</summary>
    public static string Whole(long number)
    {
        if (number < 0)
        {
            return "minus " + Whole(-number);
        }

        if (number == 0)
        {
            return Small[0];
        }

        var parts = new List<string>();
        var rest = number;
        foreach (var (size, name) in Groups)
        {
            if (rest >= size)
            {
                parts.Add($"{Hundreds((int)(rest / size))} {name}");
                rest %= size;
            }
        }

        if (rest > 0)
        {
            // "one thousand and five": the British "and" before a last part under a hundred.
            parts.Add(rest < 100 && number >= 100 ? "and " + Hundreds((int)rest) : Hundreds((int)rest));
        }

        return string.Join(' ', parts);
    }

    /// <summary>The ordinal of a number in words: "three" is "third", "twenty one" is "twenty first".</summary>
    public static string Ordinal(string words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var space = words.LastIndexOf(' ');
        var head = space < 0 ? string.Empty : words[..(space + 1)];
        var last = words[(space + 1)..];
        var ordinal = last switch
        {
            "one" => "first",
            "two" => "second",
            "three" => "third",
            "five" => "fifth",
            "eight" => "eighth",
            "nine" => "ninth",
            "twelve" => "twelfth",
            _ when last.EndsWith('y') => last[..^1] + "ieth",
            _ => last + "th",
        };
        return head + ordinal;
    }

    private static string Digits(string digits)
    {
        var trimmed = digits.TrimStart('0');
        if (trimmed.Length == 0)
        {
            return Small[0];
        }

        if (trimmed.Length > LongestNumber)
        {
            return string.Join(' ', digits.Select(d => Small[d - '0']));
        }

        return Whole(long.Parse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture));
    }

    /// <summary>A number under a thousand: "four hundred and twelve", "twelve".</summary>
    private static string Hundreds(int number)
    {
        var hundreds = number / 100;
        var rest = number % 100;
        var tens = rest < 20 ? (rest == 0 ? string.Empty : Small[rest]) : rest % 10 == 0 ? Tens[rest / 10] : $"{Tens[rest / 10]} {Small[rest % 10]}";
        return hundreds == 0 ? tens : rest == 0 ? $"{Small[hundreds]} hundred" : $"{Small[hundreds]} hundred and {tens}";
    }
}
