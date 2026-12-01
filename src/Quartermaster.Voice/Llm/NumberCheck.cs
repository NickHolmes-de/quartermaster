using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Quartermaster.Calendar;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// The check of an answer's numbers (CLOUD-10, docs/voice.md "Checking the Answer"): every number in a sentence, in
/// digits or in words, must be one that a query of the exchange returned, as returned, or a checked input of a call
/// (a count, a period's month). A date or month in the tools' form is one figure, allowed only where it is today's,
/// a month a tool was called with, or one a result holds. What the player said counts for nothing. Each
/// name the results sent is taken out of the sentence first, so that a digit in a stop's name is not read as a
/// figure. A number's sign is part of it, so that "12% left" fails where the tool said -12%, a tank running dry. A
/// lone "one" is not read as a number, since it is so often a pronoun ("the best one"); every other word of a number
/// is.
/// </summary>
internal sealed partial class NumberCheck
{
    /// <summary>The fields whose values are names from the game, taken out before a sentence is checked.</summary>
    public static IReadOnlyList<string> NameFields { get; } = ["faction", "ship", "stop", "from", "to", "place", "at", "system", "also_at", "player_at", "body", "jurisdiction"];

    /// <summary>
    /// The fields read for nothing: a place's description, whose figures are the game's text and never one the code
    /// worked out, so that a figure taken from it fails the check (docs/voice.md "The Places as Tools").
    /// </summary>
    public static IReadOnlyList<string> SkippedFields { get; } = ["description"];

    private static readonly Dictionary<string, long> Units = new(StringComparer.Ordinal)
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7,
        ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14,
        ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20,
        ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
        ["first"] = 1, ["second"] = 2, ["third"] = 3, ["fourth"] = 4, ["fifth"] = 5, ["sixth"] = 6, ["seventh"] = 7,
        ["eighth"] = 8, ["ninth"] = 9, ["tenth"] = 10, ["eleventh"] = 11, ["twelfth"] = 12, ["thirteenth"] = 13,
        ["fourteenth"] = 14, ["fifteenth"] = 15, ["sixteenth"] = 16, ["seventeenth"] = 17, ["eighteenth"] = 18,
        ["nineteenth"] = 19, ["twentieth"] = 20, ["thirtieth"] = 30, ["fortieth"] = 40, ["fiftieth"] = 50,
        ["sixtieth"] = 60, ["seventieth"] = 70, ["eightieth"] = 80, ["ninetieth"] = 90,

        // Multiples, each a ratio or a count the LLM would have worked out: "twice what salvage made".
        ["twice"] = 2, ["double"] = 2, ["couple"] = 2, ["thrice"] = 3, ["triple"] = 3,
    };

    /// <summary>The scales, a dozen among them, so that "two dozen" is 24, and their ordinals: "hundredth" is 100.</summary>
    private static readonly Dictionary<string, long> Scales = new(StringComparer.Ordinal)
    {
        ["dozen"] = 12, ["dozens"] = 12,
        ["hundred"] = 100, ["thousand"] = 1_000, ["million"] = 1_000_000, ["billion"] = 1_000_000_000,
        ["hundredth"] = 100, ["thousandth"] = 1_000, ["millionth"] = 1_000_000, ["billionth"] = 1_000_000_000,
    };

    /// <summary>The fractions, each a share of the words before it, or of one: "half" is 0.5, "three quarters" 0.75.</summary>
    private static readonly Dictionary<string, decimal> Fractions = new(StringComparer.Ordinal)
    {
        ["half"] = 0.5m, ["halves"] = 0.5m, ["quarter"] = 0.25m, ["quarters"] = 0.25m, ["thirds"] = 1m / 3,
    };

    private readonly HashSet<decimal> _allowed = [];
    private readonly HashSet<string> _allowedDates = new(StringComparer.Ordinal);
    private readonly List<string> _names = [];

    /// <summary>
    /// A number in digits, with its sign: a minus sign (a hyphen or U+2212) right before it that follows no letter or
    /// digit, so that the hyphens of a date (<c>2026-11-28</c>) or a name (<c>tier-2</c>) are not read as signs; or
    /// "minus" or "negative" before it. Only 0 to 9 are digits here and in a date, since <c>\d</c> matches every Unicode
    /// digit, which <c>decimal.Parse</c> can't read.
    /// </summary>
    [GeneratedRegex(@"(?<sign>(?<![\p{L}\p{N}])[\-\u2212]|\b(?:minus|negative)\s+)?(?<number>[0-9]{1,3}(?:,[0-9]{3})+(?:\.[0-9]+)?|[0-9]+(?:\.[0-9]+)?)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Digits();

    [GeneratedRegex(@"[a-z]+", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    /// <summary>
    /// A date as the tools give it, <c>YYYY-MM-DD</c>, or a month, <c>YYYY-MM</c>, standing alone: no digit or hyphen
    /// just before it, and no digit or hyphenated digit just after it. It is read as one figure, not as numbers.
    /// </summary>
    [GeneratedRegex(@"(?<![0-9-])[0-9]{4}-[0-9]{2}(?:-[0-9]{2})?(?![0-9]|-[0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex DateOrMonth();

    /// <summary>Allows today's date and its month, as the opening of the exchange gives them.</summary>
    public void AllowToday(DateOnly today)
    {
        _allowedDates.Add(LocalCalendar.DayOf(today));
        _allowedDates.Add(LocalCalendar.MonthOf(today));
    }

    /// <summary>
    /// Allows the checked inputs of a call <see cref="LlmTools.Parse"/> accepted: a count as its number, and a period's
    /// month as that month. Nothing else the call holds is allowed.
    /// </summary>
    public void AllowInputs(QueryCall call)
    {
        var period = call switch
        {
            EarningsCall earnings => earnings.Period,
            RunningCostsCall costs => costs.Period,
            EarningsByPlaceCall places => places.Period,
            CostsByStopCall stops => stops.Period,
            RecentRunsCall or LedgerStatusCall or FuelRoutesCall or UsualFuelCall or HydrogenCall or LastVisitCall or DayRouteCall
                or WhereIsCall or NearestCall or DistanceCall or PlacesAtCall or WhereAmICall => null,
        };
        if (period is not null && DateOrMonth().IsMatch(period.Value))
        {
            _allowedDates.Add(period.Value);
        }

        if (call.Value is RecentRunsCall recent)
        {
            _allowed.Add(recent.Count);
        }
    }

    /// <summary>The numbers and dates of a string a result holds.</summary>
    private void AllowText(string text)
    {
        foreach (Match date in DateOrMonth().Matches(text))
        {
            _allowedDates.Add(date.Value);
        }

        foreach (var number in Numbers(text))
        {
            _allowed.Add(number);
        }
    }

    /// <summary>Allows the numbers of a tool's result, and keeps the names in it to take out of a sentence.</summary>
    public void AllowResult(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var document = JsonDocument.Parse(json);
        Walk(document.RootElement, null);
    }

    /// <summary>Whether every number in the sentence is one allowed.</summary>
    public bool Passes(string sentence) => FirstFailure(sentence) is null;

    /// <summary>
    /// The first number or date of the sentence that is not allowed, as it is written in the sentence (<c>48%</c>,
    /// <c>twelve thousand</c>, <c>2026-11-29</c>); null when every one is. Only <c>measure-llm</c> is given it
    /// (docs/voice.md "Checking the Answer"), since it is a word of the answer (DATA-19).
    /// </summary>
    public string? FirstFailure(string sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        var text = sentence;
        foreach (var name in _names.OrderByDescending(n => n.Length))
        {
            text = text.Replace(name, " ", StringComparison.OrdinalIgnoreCase);
        }

        return Figures(text).FirstOrDefault(f => f.IsDate ? !_allowedDates.Contains(f.Written) : !_allowed.Contains(f.Value))?.Written;
    }

    /// <summary>
    /// Every number in the text, with its sign, so that 12 and -12 are different numbers: in digits, with or without
    /// commas, and runs of number words. A minus sign, or "minus" or "negative" just before a number, makes it negative.
    /// A date or a month in the tools' form is not among them: it is one figure, checked on its own.
    /// </summary>
    internal static List<decimal> Numbers(string text) => [.. Figures(text).Where(f => !f.IsDate).Select(f => f.Value)];

    /// <summary>A figure of a text: a number with its value, or a date or month, each as written and where it starts.</summary>
    private sealed record Figure(int Index, string Written, decimal Value, bool IsDate);

    /// <summary>The dates, months and numbers of the text, in the order they are written.</summary>
    private static List<Figure> Figures(string text)
    {
        var figures = new List<Figure>();
        foreach (Match date in DateOrMonth().Matches(text))
        {
            figures.Add(new Figure(date.Index, date.Value, 0, true));
        }

        // Each date is blanked to as many spaces, so that the positions of the numbers stay the text's.
        text = DateOrMonth().Replace(text, d => new string(' ', d.Length));
        foreach (Match match in Digits().Matches(text))
        {
            var number = decimal.Parse(match.Groups["number"].Value.Replace(",", string.Empty, StringComparison.Ordinal), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            var end = match.Index + match.Length;
            var written = text[match.Index..(end < text.Length && text[end] == '%' ? end + 1 : end)];
            figures.Add(new Figure(match.Index, written, match.Groups["sign"].Success && number != 0 ? -number : number, false));
        }

        // ToLowerInvariant maps each character to one, so the matches' positions are the text's.
        var lowered = text.ToLowerInvariant();
        var words = Word().Matches(lowered);
        for (var i = 0; i < words.Count; i++)
        {
            if (!IsNumberWord(words[i].Value))
            {
                continue;
            }

            var signed = i > 0 && words[i - 1].Value is "minus" or "negative" && Between(lowered, words[i - 1], words[i]).Trim().Length == 0;
            var start = signed ? words[i - 1].Index : words[i].Index;
            var run = new List<string>();
            while (i < words.Count && (IsNumberWord(words[i].Value) || (words[i].Value is "and" or "point" && i + 1 < words.Count && IsNumberWord(words[i + 1].Value) && run.Count > 0)))
            {
                run.Add(words[i++].Value);
            }

            if (run is ["one"] && !signed)
            {
                continue;
            }

            var value = Value(run);
            var last = words[i - 1];
            figures.Add(new Figure(start, text[start..(last.Index + last.Length)], signed && value != 0 ? -value : value, false));
        }

        figures.Sort((a, b) => a.Index.CompareTo(b.Index));
        return figures;
    }

    private static string Between(string text, Match before, Match after) =>
        text[(before.Index + before.Length)..after.Index];

    private static bool IsNumberWord(string word) => Units.ContainsKey(word) || Scales.ContainsKey(word) || Fractions.ContainsKey(word);

    /// <summary>The value of a run of number words: "twelve thousand four hundred", "zero point six", "three quarters".</summary>
    private static decimal Value(List<string> run)
    {
        long total = 0;
        long current = 0;
        decimal parts = 0;
        var fraction = string.Empty;
        var afterPoint = false;
        foreach (var word in run)
        {
            if (word == "point")
            {
                afterPoint = true;
            }
            else if (Fractions.TryGetValue(word, out var share))
            {
                parts += Math.Max(current, 1) * share;
                current = 0;
            }
            else if (afterPoint && Units.TryGetValue(word, out var digit) && digit < 10)
            {
                fraction += digit.ToString(CultureInfo.InvariantCulture);
            }
            else if (Units.TryGetValue(word, out var unit))
            {
                current += unit;
            }
            else if (Scales.TryGetValue(word, out var scale))
            {
                if (scale == 100)
                {
                    current = Math.Max(current, 1) * 100;
                }
                else
                {
                    total += Math.Max(current, 1) * scale;
                    current = 0;
                }
            }
        }

        var whole = total + current;
        return parts + (fraction.Length == 0 ? whole : decimal.Parse($"{whole}.{fraction}", CultureInfo.InvariantCulture));
    }

    private void Walk(JsonElement element, string? field)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    Walk(property.Value, property.Name);
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    Walk(item, field);
                }

                break;
            case JsonValueKind.String:
                var value = element.GetString() ?? string.Empty;
                if (field is not null && SkippedFields.Contains(field, StringComparer.Ordinal))
                {
                    break;
                }

                if (field is not null && NameFields.Contains(field, StringComparer.Ordinal))
                {
                    if (value.Length > 0)
                    {
                        _names.Add(value);
                    }
                }
                else
                {
                    AllowText(value);
                }

                break;
            case JsonValueKind.Number:
                _allowed.Add(element.GetDecimal());
                break;
        }
    }
}
