using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Quartermaster.Voice.Phrases;

/// <summary>
/// Matches the speech-to-text's text against the phrase table, word for word with no fuzzy matching, so that a near
/// miss is never the wrong action (docs/voice.md "Matching", ADR 0013). It keeps nothing.
/// </summary>
public static partial class PhraseMatcher
{
    private static readonly Dictionary<string, FixedPhrase> CommandsBySaying = BySaying(PhraseTable.Commands, c => c.Phrase, c => c.Variants);

    private static readonly Dictionary<string, WholePhrase> WholeBySaying = BySaying(
        [.. PhraseTable.Confirmations, .. PhraseTable.AppPhrases], w => w.Phrase, w => w.Variants);

    /// <summary>
    /// What <paramref name="text"/> says: no speech; a whole phrase of its own; the commands of its parts when every
    /// part matched a fixed phrase, in the order spoken; or else the whole text, unmatched, for the LLM.
    /// </summary>
    public static Utterance Match(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var normalised = Normalise(text);
        if (!normalised.Any(char.IsLetterOrDigit) || Hallucination().IsMatch(normalised))
        {
            return new NoSpeech();
        }

        // A whole phrase counts only as an utterance of its own, so that it never mixes with a game's command.
        if (WholeBySaying.TryGetValue(Polite(Spaces().Replace(normalised.Replace(',', ' '), " ").Trim()), out var whole))
        {
            return new HeardWholePhrase(whole);
        }

        // A part that is only "please" or "now" is no part, so that "gear down, please" is one command.
        var parts = Separators().Split(normalised)
            .Select(part => Polite(part.Trim()))
            .Where(part => part.Length > 0)
            .ToList();
        var commands = new List<FixedPhrase>(parts.Count);
        foreach (var part in parts)
        {
            if (!CommandsBySaying.TryGetValue(part, out var command))
            {
                return new Unmatched(text, Math.Max(parts.Count, 1));
            }

            commands.Add(command);
        }

        return commands.Count > 0 ? new HeardCommands(commands) : new Unmatched(text, 1);
    }

    /// <summary>
    /// The text as it is matched: the model's noise markers (<c>[BLANK_AUDIO]</c>, <c>(wind blowing)</c>) taken out,
    /// lower-cased, hyphens made spaces, punctuation other than commas taken out, and runs of spaces made one.
    /// </summary>
    public static string Normalise(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lower = Markers().Replace(text, " ").ToLower(CultureInfo.InvariantCulture);
        var kept = new StringBuilder(lower.Length);
        foreach (var c in lower)
        {
            if (char.IsLetterOrDigit(c) || c == ',')
            {
                kept.Append(c);
            }
            else if (char.IsWhiteSpace(c) || c == '-')
            {
                kept.Append(' ');
            }
        }

        return Spaces().Replace(kept.ToString(), " ").Trim(' ', ',');
    }

    /// <summary>A part without "please" at either end and without a leading "now".</summary>
    private static string Polite(string part)
    {
        string before;
        do
        {
            before = part;
            part = StripWord(part, "please");
            part = StripStart(part, "now");
        }
        while (!string.Equals(part, before, StringComparison.Ordinal));

        return part;
    }

    private static string StripWord(string part, string word)
    {
        part = StripStart(part, word);
        if (string.Equals(part, word, StringComparison.Ordinal))
        {
            return string.Empty;
        }

        return part.EndsWith(" " + word, StringComparison.Ordinal) ? part[..^(word.Length + 1)] : part;
    }

    private static string StripStart(string part, string word) =>
        string.Equals(part, word, StringComparison.Ordinal) ? string.Empty :
        part.StartsWith(word + " ", StringComparison.Ordinal) ? part[(word.Length + 1)..] : part;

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

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();

    /// <summary>
    /// A normalised text made only of what the model writes for a clip with no speech: on silence and faint noise it
    /// gives "you", repeated, or the closings of the videos it learnt from, so that such a clip is dropped and not
    /// handed on as an utterance.
    /// </summary>
    [GeneratedRegex(@"^(?:(?:thank you|thanks for watching|you|bye)[ ,]*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex Hallucination();
}
