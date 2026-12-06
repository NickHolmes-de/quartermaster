using System.Buffers;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Quartermaster.Calendar;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// The check of an answer's numbers, which only <c>measure-llm</c> runs (<see cref="AnswerCheck"/>, ADR 0038,
/// docs/voice-llm-checking.md "Checking the Answer"): every number in a
/// sentence, in digits or in words, must be one that a query of the exchange returned, as returned, or a checked input
/// of a call (a count, a period's month, a <c>query</c>'s bare <c>LIMIT</c> and the dates it wrote). A date or month in
/// the tools' form is one figure, allowed only where it is today's, a month a tool was called with or a <c>query</c>
/// wrote, or one a result holds; the year of a month by its name ("November 2026") passes where that month does. What the player said counts for nothing. Each name the results sent is taken out of
/// the sentence first, with each of its words that holds a letter and a digit ("F7C-M"), so that a digit in a stop's
/// name, or in a ship's said in part, is not read as a figure. A number's sign is part of it, so that
/// "12% left" fails where the tool said -12%, a tank running dry. A lone "one" is not read as a number, since it is so
/// often a pronoun ("the best one"), except after a number and "and" ("five and one"); every other word of a number is.
/// "And" is part of a number only after a scale ("one hundred and three"), so that "five and three" is two numbers.
/// "Second" as a unit of time ("per second", "a second" at a clause's end) is not the ordinal 2.
/// </summary>
internal sealed partial class NumberCheck
{
    /// <summary>
    /// The fields of the debriefs' figures whose values are names from the game, taken out before a sentence is
    /// checked. A query's result names its own, by its columns' kinds (<see cref="StoreQueryRun.Names"/>).
    /// </summary>
    public static IReadOnlyList<string> NameFields { get; } = ["faction", "ship"];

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

    /// <summary>The words of <see cref="Units"/> and <see cref="Scales"/> that are ordinals, so that a run holding one is <see cref="FigureKind.Ordinal"/>.</summary>
    private static readonly HashSet<string> Ordinals = new(StringComparer.Ordinal)
    {
        "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "eleventh",
        "twelfth", "thirteenth", "fourteenth", "fifteenth", "sixteenth", "seventeenth", "eighteenth", "nineteenth",
        "twentieth", "thirtieth", "fortieth", "fiftieth", "sixtieth", "seventieth", "eightieth", "ninetieth",
        "hundredth", "thousandth", "millionth", "billionth",
    };

    /// <summary>
    /// The words of <see cref="Units"/> and <see cref="Scales"/> that are multiples, so that a run holding one, or a
    /// fraction, is <see cref="FigureKind.FractionOrMultiple"/>.
    /// </summary>
    private static readonly HashSet<string> Multiples = new(StringComparer.Ordinal)
    {
        "twice", "double", "couple", "thrice", "triple", "dozen", "dozens",
    };

    // The word tables looked up by a span of the text, so that no word is made a string to be looked up.
    private static readonly Dictionary<string, long>.AlternateLookup<ReadOnlySpan<char>> UnitsBySpan = Units.GetAlternateLookup<ReadOnlySpan<char>>();
    private static readonly Dictionary<string, long>.AlternateLookup<ReadOnlySpan<char>> ScalesBySpan = Scales.GetAlternateLookup<ReadOnlySpan<char>>();
    private static readonly Dictionary<string, decimal>.AlternateLookup<ReadOnlySpan<char>> FractionsBySpan = Fractions.GetAlternateLookup<ReadOnlySpan<char>>();
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> OrdinalsBySpan = Ordinals.GetAlternateLookup<ReadOnlySpan<char>>();
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> MultiplesBySpan = Multiples.GetAlternateLookup<ReadOnlySpan<char>>();

    private readonly HashSet<decimal> _allowed = [];
    private readonly HashSet<string> _allowedDates = new(StringComparer.Ordinal);
    private readonly List<string> _names = [];
    private readonly HashSet<string> _designations = new(StringComparer.OrdinalIgnoreCase);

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

    /// <summary>
    /// A month by its name before four digits, "November 2026", whose digits may be read as the month in the tools'
    /// form, 2026-11 (#527). Its name is the match's leading letters and its digits the last four.
    /// </summary>
    [GeneratedRegex(@"\b(?:january|february|march|april|may|june|july|august|september|october|november|december),?\s+[0-9]{4}(?![0-9]|-[0-9])",RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex MonthByName();

    private static readonly string[] MonthNames =
        ["january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"];

    /// <summary>Allows today's date and its month, as the opening of the exchange gives them.</summary>
    public void AllowToday(DateOnly today)
    {
        _allowedDates.Add(LocalCalendar.DayOf(today));
        _allowedDates.Add(LocalCalendar.MonthOf(today));
    }

    /// <summary>The most a <c>query</c>'s own <c>LIMIT</c> may be and still be allowed, as many rows as a result sends.</summary>
    public const int MostLimitAllowed = StoreQueryTool.MostRows;

    /// <summary>
    /// Allows the checked inputs of a <c>query</c> that ran: its outer select's <c>LIMIT</c> when it is one bare literal
    /// of <see cref="MostLimitAllowed"/> or less, and each date or month it wrote in the tools' form, whole (#428).
    /// Nothing else the call holds is allowed.
    /// </summary>
    public void AllowInputs(SqlQueryCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        var written = QueryNumbers.Of(call.Sql);
        if (written.Limit is { } limit and <= MostLimitAllowed)
        {
            _allowed.Add(limit);
        }

        _allowedDates.UnionWith(written.Dates);
    }

    /// <summary>The numbers and dates of a string a result holds.</summary>
    private void AllowText(string text)
    {
        foreach (var figure in Figures(text))
        {
            if (figure.Date is { } date)
            {
                _allowedDates.Add(date);
            }

            if (figure.Kind is not FigureKind.DateOrMonth)
            {
                _allowed.Add(figure.Value);
            }
        }
    }

    /// <summary>
    /// Keeps names to take out of a sentence: a <c>query</c>'s result has no fields named for its names, so its runner
    /// gives the values of its name columns (<see cref="StoreQueryTool"/>).
    /// </summary>
    public void AllowNames(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        foreach (var name in names.Where(n => n.Length > 0))
        {
            AddName(name);
        }
    }

    /// <summary>Keeps a name, and its designations, to take out of a sentence.</summary>
    private void AddName(string name)
    {
        _names.Add(name);
        _designations.UnionWith(DesignationsOf(name));
    }

    /// <summary>
    /// Allows the numbers and dates of a <c>query</c>'s values, as its runner chose them (<see cref="StoreQueryRun.Allowed"/>):
    /// its JSON is not read, since its column names are the query's and would allow what the query wrote.
    /// </summary>
    public void AllowValues(IEnumerable<string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var value in values)
        {
            AllowText(value);
        }
    }

    /// <summary>Allows the numbers of a tool's result, and keeps the names in it to take out of a sentence.</summary>
    public void AllowResult(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        AllowResult(json.AsMemory());
    }

    /// <summary>Allows the numbers of a tool's result as the allow-list wrote it, in UTF-8, read without a string of it.</summary>
    public void AllowResult(ReadOnlyMemory<byte> utf8)
    {
        using var document = JsonDocument.Parse(utf8);
        Walk(document.RootElement, null);
    }

    /// <summary>Allows the numbers of a tool's result given as part of a longer text, which is not copied to be read.</summary>
    public void AllowResult(ReadOnlyMemory<char> json)
    {
        using var document = JsonDocument.Parse(json);
        Walk(document.RootElement, null);
    }

    /// <summary>Whether every number in the sentence is one allowed.</summary>
    public bool Passes(string sentence) => FirstFailure(sentence) is null;

    /// <summary>
    /// The first number or date of the sentence that is not allowed, as it is written in the sentence (<c>48%</c>,
    /// <c>twelve thousand</c>, <c>2026-11-29</c>), with its kind; null when every one is. Only <c>measure-llm</c> is
    /// given what is written (docs/voice-llm-checking.md "Checking the Answer"), since it is a word of the answer
    /// (DATA-19); the app's log is given the kind alone.
    /// </summary>
    public FailedFigure? FirstFailure(string sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        var text = sentence;
        foreach (var name in _names.OrderByDescending(n => n.Length))
        {
            text = text.Replace(name, " ", StringComparison.OrdinalIgnoreCase);
        }

        foreach (var designation in _designations.OrderByDescending(d => d.Length))
        {
            text = WithoutWord(text, designation);
        }

        return Figures(text).FirstOrDefault(f => !Allowed(f)) is { } failed
            ? new FailedFigure(failed.Written, failed.Kind)
            : null;
    }

    /// <summary>
    /// Whether a figure is allowed: a date or month in the tools' form as an allowed date, a number as an allowed number,
    /// and the year of a month by its name as either, so that "November 2026" passes where 2026-11 does and reading it
    /// as a month never fails what its number alone would pass ("in March 1500 aUEC").
    /// </summary>
    private bool Allowed(Figure figure) =>
        figure.Kind is FigureKind.DateOrMonth
            ? _allowedDates.Contains(figure.Date!)
            : _allowed.Contains(figure.Value) || (figure.Date is { } date && _allowedDates.Contains(date));

    /// <summary>
    /// The designations of a name: its words with a letter before their first digit, such as <c>F7C-M</c> in "Anvil
    /// F7C-M Super Hornet", without the punctuation around them, so that an answer that says only part of a name ("the
    /// F7C-M") is not read as holding a figure (#499). A word that starts with its digits is none, so that a word of
    /// digits alone ("Stanton 3") or a number with a unit ("4x", "3rd") in a name doesn't let that figure pass anywhere
    /// in the sentence.
    /// </summary>
    internal static IEnumerable<string> DesignationsOf(string name) =>
        name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(TrimToLettersAndDigits)
            .Where(IsDesignation);

    /// <summary>Whether a word has a letter before its first digit.</summary>
    private static bool IsDesignation(string word)
    {
        var first = word.AsSpan().IndexOfAnyInRange('0', '9');
        return first > 0 && word[..first].Any(char.IsLetter);
    }

    /// <summary>
    /// The text with every whole-word occurrence of <paramref name="word"/> blanked, matched without case: one with no
    /// letter or digit on either side, so that a designation such as <c>C2</c> is not taken out of "C20" or "125aUEC".
    /// </summary>
    private static string WithoutWord(string text, string word)
    {
        var at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            return text;
        }

        var result = new System.Text.StringBuilder(text.Length);
        var from = 0;
        for (; at >= 0; at = text.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = at + word.Length;
            if (at < from
                || (at > 0 && char.IsLetterOrDigit(text[at - 1]))
                || (end < text.Length && char.IsLetterOrDigit(text[end])))
            {
                continue;
            }

            result.Append(text, from, at - from).Append(' ');
            from = end;
        }

        return result.Append(text, from, text.Length - from).ToString();
    }

    private static string TrimToLettersAndDigits(string word)
    {
        var start = 0;
        var end = word.Length;
        while (start < end && !char.IsLetterOrDigit(word[start]))
        {
            start++;
        }

        while (end > start && !char.IsLetterOrDigit(word[end - 1]))
        {
            end--;
        }

        return word[start..end];
    }

    /// <summary>
    /// Every number in the text, with its sign, so that 12 and -12 are different numbers: in digits, with or without
    /// commas, and runs of number words. A minus sign, or "minus" or "negative" just before a number, makes it negative.
    /// A date or a month in the tools' form is not among them: it is one figure, checked on its own.
    /// </summary>
    internal static List<decimal> Numbers(string text) => [.. Figures(text).Where(f => f.Kind is not FigureKind.DateOrMonth).Select(f => f.Value)];

    /// <summary>
    /// A figure of a text: a number with its value, or a date or month with its tools' form (<paramref name="Date"/>),
    /// each as written, where it starts, and its kind. A number that is the year of a month by its name has the month's
    /// tools' form as its <paramref name="Date"/> too (<see cref="Allowed"/>).
    /// </summary>
    private sealed record Figure(int Index, string Written, decimal Value, FigureKind Kind, string? Date = null);

    /// <summary>
    /// The dates, months and numbers of the text, in the order they are written. The text is read from one copy, its
    /// dates blanked and then lower-cased in place, by the matches' positions, so that only a figure's written form is
    /// made a string.
    /// </summary>
    private static List<Figure> Figures(string text)
    {
        char[]? rented = null;
        Span<char> copy = text.Length <= 512 ? stackalloc char[text.Length] : (rented = ArrayPool<char>.Shared.Rent(text.Length)).AsSpan(0, text.Length);
        try
        {
            text.CopyTo(copy);
            return Figures(text, copy);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    private static List<Figure> Figures(string text, Span<char> copy)
    {
        var figures = new List<Figure>();
        foreach (var date in DateOrMonth().EnumerateMatches(text))
        {
            var written = text.Substring(date.Index, date.Length);
            figures.Add(new Figure(date.Index, written, 0, FigureKind.DateOrMonth, written));

            // Each date is blanked to as many spaces, so that the positions of the numbers stay the text's.
            copy.Slice(date.Index, date.Length).Fill(' ');
        }

        // The years of the months by their names, by where their digits start; made only when the text has one.
        Dictionary<int, string>? years = null;
        foreach (var month in MonthByName().EnumerateMatches(copy))
        {
            var matched = copy.Slice(month.Index, month.Length);
            var letters = 0;
            while (char.IsLetter(matched[letters]))
            {
                letters++;
            }

            var number = 1;
            while (!matched[..letters].Equals(MonthNames[number - 1], StringComparison.OrdinalIgnoreCase))
            {
                number++;
            }

            (years ??= [])[month.Index + month.Length - 4] = string.Create(CultureInfo.InvariantCulture, $"{matched[^4..]}-{number:00}");
        }

        foreach (var match in Digits().EnumerateMatches(copy))
        {
            // The sign, a minus or a word, holds no digit: the number starts at the match's first digit.
            var matched = copy.Slice(match.Index, match.Length);
            var digitAt = matched.IndexOfAnyInRange('0', '9');
            var number = decimal.Parse(matched[digitAt..], NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, CultureInfo.InvariantCulture);
            var end = match.Index + match.Length;
            var written = text[match.Index..(end < text.Length && text[end] == '%' ? end + 1 : end)];
            var month = digitAt == 0 && years is not null && years.TryGetValue(match.Index, out var date) ? date : null;
            figures.Add(new Figure(match.Index, written, digitAt > 0 && number != 0 ? -number : number, FigureKind.Digits, month));
        }

        // Lowering maps each character to one, so the matches' positions are the text's.
        foreach (ref var character in copy)
        {
            character = char.ToLowerInvariant(character);
        }

        ReadOnlySpan<char> lowered = copy;
        var words = new List<Range>();
        foreach (var word in Word().EnumerateMatches(lowered))
        {
            words.Add(word.Index..(word.Index + word.Length));
        }

        for (var i = 0; i < words.Count; i++)
        {
            if (!IsNumberWord(lowered[words[i]]) || IsUnitOfTime(lowered, words, i))
            {
                continue;
            }

            var signed = i > 0 && lowered[words[i - 1]] is "minus" or "negative" && lowered[words[i - 1].End..words[i].Start].Trim().IsEmpty;
            var start = signed ? words[i - 1].Start.Value : words[i].Start.Value;
            var first = i;
            while (i < words.Count && (IsNumberWord(lowered[words[i]]) || (JoinsRun(lowered, words, i) && i > first && i + 1 < words.Count && IsNumberWord(lowered[words[i + 1]]))))
            {
                i++;
            }

            // A lone "one" is a number after a count and "and" ("five and one"), so that it is checked there.
            var afterCount = first > 1 && lowered[words[first - 1]] is "and" && IsNumberWord(lowered[words[first - 2]]);
            if (i - first == 1 && lowered[words[first]] is "one" && !signed && !afterCount)
            {
                continue;
            }

            var value = Value(lowered, words, first, i);
            figures.Add(new Figure(start, text[start..words[i - 1].End.Value], signed && value != 0 ? -value : value, KindOf(lowered, words, first, i)));
        }

        figures.Sort((a, b) => a.Index.CompareTo(b.Index));
        return figures;
    }

    /// <summary>
    /// The kind of a run of number words, by the tables its words were read from: a fraction or multiple if it holds
    /// one, otherwise an ordinal if it holds one, otherwise a number in words.
    /// </summary>
    private static FigureKind KindOf(ReadOnlySpan<char> text, List<Range> words, int from, int to)
    {
        var kind = FigureKind.Words;
        for (var i = from; i < to; i++)
        {
            var word = text[words[i]];
            if (FractionsBySpan.ContainsKey(word) || MultiplesBySpan.Contains(word))
            {
                return FigureKind.FractionOrMultiple;
            }

            if (OrdinalsBySpan.Contains(word))
            {
                kind = FigureKind.Ordinal;
            }
        }

        return kind;
    }

    /// <summary>
    /// Whether the word at <paramref name="at"/>, inside a run, joins the run to the number word after it: "point"
    /// always, and "and" only after "hundred", "thousand", "million" or "billion", where English puts it inside a
    /// number ("one hundred and three"), so that two counts joined by "and" ("five and three") are two numbers (#438).
    /// Neither joins across punctuation: "two hundred, and five" is two numbers.
    /// </summary>
    private static bool JoinsRun(ReadOnlySpan<char> text, List<Range> words, int at)
    {
        if (at == 0 || at + 1 >= words.Count
            || !text[words[at - 1].End..words[at].Start].Trim().IsEmpty
            || !text[words[at].End..words[at + 1].Start].Trim().IsEmpty)
        {
            return false;
        }

        return text[words[at]] switch
        {
            "point" => true,
            "and" => text[words[at - 1]] is "hundred" or "thousand" or "million" or "billion",
            _ => false,
        };
    }

    /// <summary>
    /// Whether the word at <paramref name="at"/> is "second" as a unit of time, so that it is not read as the ordinal 2,
    /// as "points" is no figure (#490): straight after "per", by a space or a hyphen ("21,600 points per second",
    /// "per-second"), or after "a", "each" or "every" at the end of a clause ("21,600 points a second."), where no
    /// word follows that it could count. "Every second run" and "a second contract" stay ordinals, as "the second run" does.
    /// </summary>
    private static bool IsUnitOfTime(ReadOnlySpan<char> text, List<Range> words, int at)
    {
        if (at == 0 || text[words[at]] is not "second")
        {
            return false;
        }

        var gap = text[words[at - 1].End..words[at].Start].Trim();
        if (!gap.IsEmpty && gap is not "-")
        {
            return false;
        }

        return text[words[at - 1]] switch
        {
            "per" => true,
            "a" or "each" or "every" => gap.IsEmpty && EndsClause(text[words[at].End..]),
            _ => false,
        };
    }

    /// <summary>Whether the text after a word ends its clause: nothing, or a punctuation mark, before any other word or number.</summary>
    private static bool EndsClause(ReadOnlySpan<char> after)
    {
        var rest = after.TrimStart();
        return rest.IsEmpty || !char.IsLetterOrDigit(rest[0]);
    }

    private static bool IsNumberWord(ReadOnlySpan<char> word) =>
        UnitsBySpan.ContainsKey(word) || ScalesBySpan.ContainsKey(word) || FractionsBySpan.ContainsKey(word);

    /// <summary>
    /// The value of a run of number words, <paramref name="words"/> from <paramref name="from"/> up to
    /// <paramref name="to"/>: "twelve thousand four hundred", "zero point six", "three quarters". The digits after
    /// "point" are added by arithmetic, a tenth, a hundredth and so on.
    /// </summary>
    private static decimal Value(ReadOnlySpan<char> text, List<Range> words, int from, int to)
    {
        long total = 0;
        long current = 0;
        decimal parts = 0;
        decimal fraction = 0;
        var place = 1m;
        var afterPoint = false;
        for (var i = from; i < to; i++)
        {
            var word = text[words[i]];
            if (word is "point")
            {
                afterPoint = true;
            }
            else if (FractionsBySpan.TryGetValue(word, out var share))
            {
                parts += Math.Max(current, 1) * share;
                current = 0;
            }
            else if (afterPoint && UnitsBySpan.TryGetValue(word, out var digit) && digit < 10)
            {
                place /= 10;
                fraction += digit * place;
            }
            else if (UnitsBySpan.TryGetValue(word, out var unit))
            {
                current += unit;
            }
            else if (ScalesBySpan.TryGetValue(word, out var scale))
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

        return parts + total + current + fraction;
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
                if (field is not null && NameFields.Contains(field, StringComparer.Ordinal))
                {
                    if (value.Length > 0)
                    {
                        AddName(value);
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
