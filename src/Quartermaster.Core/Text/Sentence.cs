namespace Quartermaster.Text;

/// <summary>
/// Where a sentence ends, by one rule for every text the app splits or cuts: a stop (<c>.</c>, <c>!</c> or
/// <c>?</c>) followed by white space, so that a spoken answer, the voice's sentences and a place's capped description
/// agree on it.
/// </summary>
public static class Sentence
{
    /// <summary>Whether a sentence ends at <paramref name="current"/>, which <paramref name="next"/> follows.</summary>
    public static bool EndsAt(char current, char next) => current is '.' or '!' or '?' && char.IsWhiteSpace(next);

    /// <summary>The sentences of a text, each with its stop and trimmed, empty ones left out.</summary>
    public static IReadOnlyList<string> Split(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var sentences = new List<string>();
        var start = 0;
        for (var i = 0; i + 1 < text.Length; i++)
        {
            if (EndsAt(text[i], text[i + 1]))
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
