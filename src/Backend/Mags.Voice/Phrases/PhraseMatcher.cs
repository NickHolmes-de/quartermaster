using System.Buffers;
using System.Text.RegularExpressions;

namespace Mags.Voice.Phrases;

/// <summary>
/// Matches the speech-to-text's text against the phrase table, word for word with no fuzzy matching, so that a near
/// miss is never the wrong action (docs/voice-commands.md "Matching", ADR 0013). It keeps nothing.
/// </summary>
public static partial class PhraseMatcher
{
    private static readonly Dictionary<string, FixedPhrase> CommandsBySaying = BySaying(PhraseTable.Commands, c => c.Phrase, c => c.Variants);

    private static readonly Dictionary<string, WholePhrase> WholeBySaying = BySaying(
        [.. PhraseTable.Confirmations, .. PhraseTable.AppPhrases], w => w.Phrase, w => w.Variants);

    // The same tables looked up by a span of the normalised text, so that a part is never made a string to be looked up.
    private static readonly Dictionary<string, FixedPhrase>.AlternateLookup<ReadOnlySpan<char>> CommandsBySpan =
        CommandsBySaying.GetAlternateLookup<ReadOnlySpan<char>>();

    private static readonly Dictionary<string, WholePhrase>.AlternateLookup<ReadOnlySpan<char>> WholeBySpan =
        WholeBySaying.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>The longest text normalised on the stack; a longer one goes through a rented buffer.</summary>
    private const int LongestStackText = 512;

    /// <summary>
    /// What <paramref name="text"/> says: no speech; a whole phrase of its own; the commands of its parts when every
    /// part matched a fixed phrase, in the order spoken; or else the whole text, unmatched, for the LLM.
    /// </summary>
    public static Utterance Match(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Normalised once into the stack, or a rented buffer for a long text, and matched from it as spans, so that a
        // match makes no string but the utterance's own.
        char[]? rented = null;
        Span<char> buffer = text.Length <= LongestStackText ? stackalloc char[text.Length] : (rented = ArrayPool<char>.Shared.Rent(text.Length));
        try
        {
            return Match(text, buffer[..Normalise(text, buffer)]);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    private static Utterance Match(string text, ReadOnlySpan<char> normalised)
    {
        if (normalised.IndexOfAnyExcept(' ', ',') < 0 || Hallucination().IsMatch(normalised))
        {
            return new NoSpeech();
        }

        // A whole phrase counts only as an utterance of its own, so that it never mixes with a game's command.
        Span<char> spoken = normalised.Length <= LongestStackText ? stackalloc char[normalised.Length] : new char[normalised.Length];
        if (WholeBySpan.TryGetValue(Polite(WithoutCommas(normalised, spoken)), out var whole))
        {
            return new HeardWholePhrase(whole);
        }

        // A part that is only "please" or "now" is no part, so that "gear down, please" is one command. Once one part
        // matches nothing, the rest are only counted.
        var commands = new List<FixedPhrase>();
        var parts = 0;
        var matched = true;
        foreach (var range in Separators().EnumerateSplits(normalised))
        {
            var part = Polite(normalised[range].Trim());
            if (part.IsEmpty)
            {
                continue;
            }

            parts++;
            if (matched && CommandsBySpan.TryGetValue(part, out var command))
            {
                commands.Add(command);
            }
            else
            {
                matched = false;
            }
        }

        if (!matched)
        {
            return new Unmatched(text, Math.Max(parts, 1));
        }

        return commands.Count > 0 ? new HeardCommands(commands) : new Unmatched(text, 1);
    }

    /// <summary>
    /// The text as the overlay shows it (docs/overlay.md "The Voice Panel"): the model's noise markers taken out, and
    /// runs of white space made one space, with its case and punctuation kept.
    /// </summary>
    public static string Shown(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Join(' ', Markers().Replace(text, " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// The text as it is matched: the model's noise markers (<c>[BLANK_AUDIO]</c>, <c>(wind blowing)</c>) taken out,
    /// lower-cased, hyphens made spaces, punctuation other than commas taken out, and runs of spaces made one.
    /// </summary>
    public static string Normalise(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var buffer = new char[text.Length];
        return new string(buffer, 0, Normalise(text, buffer));
    }

    /// <summary>
    /// Normalises <paramref name="text"/> into <paramref name="into"/>, of at least its length, in one pass, and gives
    /// the length written. A marker becomes one space, so the text never grows.
    /// </summary>
    private static int Normalise(string text, Span<char> into)
    {
        var length = 0;
        var space = false;
        var from = 0;
        foreach (var marker in Markers().EnumerateMatches(text))
        {
            Keep(text.AsSpan(from, marker.Index - from), into, ref length, ref space);
            space = true;
            from = marker.Index + marker.Length;
        }

        Keep(text.AsSpan(from), into, ref length, ref space);

        // Commas are kept inside the text, and taken off its ends with the spaces; the copy may overlap, which CopyTo allows.
        var kept = into[..length];
        var trimmed = kept.Trim(", ");
        kept.Slice(length - kept.TrimStart(", ").Length, trimmed.Length).CopyTo(into);
        return trimmed.Length;
    }

    /// <summary>
    /// Copies the characters kept, lower-cased: letters, digits and commas, with a run of white space and hyphens made
    /// one space, and the rest left out.
    /// </summary>
    private static void Keep(ReadOnlySpan<char> text, Span<char> into, ref int length, ref bool space)
    {
        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c) || c == ',')
            {
                if (space && length > 0)
                {
                    into[length++] = ' ';
                }

                space = false;
                into[length++] = char.ToLowerInvariant(c);
            }
            else if (char.IsWhiteSpace(c) || c == '-')
            {
                space = true;
            }
        }
    }

    /// <summary>The normalised text with its commas made spaces, runs of spaces made one, and trimmed, written into <paramref name="into"/>.</summary>
    private static ReadOnlySpan<char> WithoutCommas(ReadOnlySpan<char> normalised, Span<char> into)
    {
        var length = 0;
        var space = false;
        foreach (var c in normalised)
        {
            if (c is ' ' or ',')
            {
                space = true;
            }
            else
            {
                if (space && length > 0)
                {
                    into[length++] = ' ';
                }

                space = false;
                into[length++] = c;
            }
        }

        return into[..length];
    }

    /// <summary>A part without "please" or "now" at either end.</summary>
    private static ReadOnlySpan<char> Polite(ReadOnlySpan<char> part)
    {
        int before;
        do
        {
            before = part.Length;
            part = StripWord(part, "please");
            part = StripWord(part, "now");
        }
        while (part.Length != before);

        return part;
    }

    private static ReadOnlySpan<char> StripWord(ReadOnlySpan<char> part, string word)
    {
        part = StripStart(part, word);
        if (part.SequenceEqual(word))
        {
            return [];
        }

        return part.Length > word.Length && part.EndsWith(word, StringComparison.Ordinal) && part[^(word.Length + 1)] == ' '
            ? part[..^(word.Length + 1)]
            : part;
    }

    private static ReadOnlySpan<char> StripStart(ReadOnlySpan<char> part, string word) =>
        part.SequenceEqual(word) ? [] :
        part.Length > word.Length && part.StartsWith(word, StringComparison.Ordinal) && part[word.Length] == ' ' ? part[(word.Length + 1)..] : part;

    private static Dictionary<string, T> BySaying<T>(IEnumerable<T> phrases, Func<T, string> phrase, Func<T, IReadOnlyList<string>> variants)
    {
        var table = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var entry in phrases)
        {
            table.TryAdd(phrase(entry), entry);
            foreach (var variant in variants(entry))
            {
                table.TryAdd(variant, entry);
            }
        }

        return table;
    }

    /// <summary>
    /// Where one utterance is split into its parts: commas, " and ", " then " and " and then ", and a comma followed by
    /// one of them (", and then").
    /// </summary>
    [GeneratedRegex(@"\s*,\s*(?:and\s+then\s+|and\s+|then\s+)?|\s+and\s+then\s+|\s+and\s+|\s+then\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Separators();

    /// <summary>The model's markers for what is not speech: text in square brackets, round brackets or asterisks.</summary>
    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*", RegexOptions.CultureInvariant)]
    private static partial Regex Markers();

    /// <summary>
    /// A normalised text made only of what the model writes for a clip with no speech: on silence and faint noise it
    /// gives "you", repeated, or the closings of the videos it learnt from, so that such a clip is dropped and not
    /// handed on as an utterance.
    /// </summary>
    [GeneratedRegex(@"^(?:(?:thank you|thanks for watching|you|bye)[ ,]*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex Hallucination();
}
