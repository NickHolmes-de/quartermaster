namespace Quartermaster.Text;

/// <summary>
/// Where a sentence ends, by one rule for every text the app splits or cuts: a stop (<c>.</c>, <c>!</c> or
/// <c>?</c>) followed by white space, so that a spoken answer, the voice's sentences and a place's capped description
/// agree on it. A full stop after an abbreviation the game's names use ends none: "Sr.", "Jr.", "St." and "Mk."
/// always, and "No." when a digit follows its space, so that "Sr. Contractor" stays one standing and "No. You need…"
/// still ends a sentence.
/// </summary>
public static class Sentence
{
    /// <summary>
    /// Whether a sentence ends at <paramref name="at"/> in <paramref name="text"/>. The three characters before it and
    /// the two after it decide, so that a window of those gives the answer the whole text would; a text that ends
    /// sooner is read as having nothing more.
    /// </summary>
    public static bool EndsAt(ReadOnlySpan<char> text, int at)
    {
        if (at + 1 >= text.Length || text[at] is not ('.' or '!' or '?') || !char.IsWhiteSpace(text[at + 1]))
        {
            return false;
        }

        if (text[at] != '.')
        {
            return true;
        }

        return WordBefore(text, at) switch
        {
            "Sr" or "Jr" or "St" or "Mk" => false,
            "No" => at + 2 >= text.Length || !char.IsAsciiDigit(text[at + 2]),
            _ => true,
        };
    }

    /// <summary>
    /// Whether the character that has yet to follow <paramref name="text"/> decides if a sentence ends at
    /// <paramref name="at"/>: a "No." and its space at the text's end, so that a text read as it streams in waits for
    /// it.
    /// </summary>
    public static bool WaitsAt(ReadOnlySpan<char> text, int at) =>
        at + 2 == text.Length && text[at] == '.' && char.IsWhiteSpace(text[at + 1]) && WordBefore(text, at) is "No";

    /// <summary>The letters just before <paramref name="at"/>.</summary>
    private static ReadOnlySpan<char> WordBefore(ReadOnlySpan<char> text, int at)
    {
        var start = at;
        while (start > 0 && char.IsLetter(text[start - 1]))
        {
            start--;
        }

        return text[start..at];
    }

    /// <summary>The sentences of a text, each with its stop and trimmed, empty ones left out.</summary>
    public static IReadOnlyList<string> Split(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var sentences = new List<string>();
        var start = 0;
        for (var i = 0; i + 1 < text.Length; i++)
        {
            if (EndsAt(text, i))
            {
                Add(sentences, text.AsSpan(start, i + 1 - start));
                start = i + 1;
            }
        }

        Add(sentences, text.AsSpan(start));
        return sentences;
    }

    /// <summary>A word with its first letter a capital, as a sentence starts.</summary>
    public static string Capital(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];
    }

    /// <summary>Adds a sentence trimmed, made a string once.</summary>
    private static void Add(List<string> sentences, ReadOnlySpan<char> sentence)
    {
        var trimmed = sentence.Trim();
        if (!trimmed.IsEmpty)
        {
            sentences.Add(new string(trimmed));
        }
    }
}
