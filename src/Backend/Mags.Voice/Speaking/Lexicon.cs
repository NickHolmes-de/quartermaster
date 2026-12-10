using System.Text;
using System.Text.RegularExpressions;

namespace Mags.Voice.Speaking;

/// <summary>
/// The words the voice knows: Kokoro's British English lexicon and the game's own (docs/voice-speaking.md "The Speaking Voice"). The voice skips a word
/// in neither without a sound, and names it on its standard error, so each word is looked up here first, and one in
/// neither is spelled out letter by letter. The count of words spelled is logged, never a word, since it can be text
/// from the game (docs/voice-speaking.md "The Speaking Voice").
/// </summary>
public sealed partial class Lexicon
{
    /// <summary>The longest word lowered on the stack; a longer one is lowered into an array.</summary>
    private const int LongestStackWord = 128;

    private readonly HashSet<string> _words;
    private readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> _lookup;

    public Lexicon(IEnumerable<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        _words = new HashSet<string>(words.Select(w => w.ToLowerInvariant()), StringComparer.Ordinal);
        _lookup = _words.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    /// <summary>A word, as the voice splits text into them: letters, with apostrophes inside.</summary>
    [GeneratedRegex(@"\p{L}+(?:'\p{L}+)*", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    /// <summary>The words of lexicon files, one entry a line with the word first, lower-cased as the voice looks them up.</summary>
    public static Lexicon Read(params string[] paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var words = new List<string>();
        foreach (var path in paths)
        {
            foreach (var line in File.ReadLines(path, Encoding.UTF8))
            {
                var end = line.IndexOfAny([' ', '\t']);
                if (end > 0)
                {
                    words.Add(line[..end]);
                }
            }
        }

        return new Lexicon(words);
    }

    public int Count => _words.Count;

    public bool Knows(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return Knows(word.AsSpan());
    }

    /// <summary>Whether a word is one of the lexicons', lowered into the stack and looked up without a string.</summary>
    public bool Knows(ReadOnlySpan<char> word)
    {
        Span<char> lower = word.Length <= LongestStackWord ? stackalloc char[word.Length] : new char[word.Length];
        var length = word.ToLowerInvariant(lower);
        return _lookup.Contains(lower[..length]);
    }

    /// <summary>
    /// Text made by <see cref="SpokenText.ForVoice"/> with every word the lexicons lack spelled out, a letter a word.
    /// A letter that is no word of the lexicons either is left out, so that nothing reaches the voice that it would
    /// skip. <paramref name="spelled"/> is the count of words spelled out. Built in one pass over the words' matches.
    /// </summary>
    public string Prepare(string text, out int spelled)
    {
        ArgumentNullException.ThrowIfNull(text);
        spelled = 0;
        StringBuilder? prepared = null;
        var copied = 0;
        foreach (var match in Word().EnumerateMatches(text))
        {
            var word = text.AsSpan(match.Index, match.Length);
            if (Knows(word))
            {
                continue;
            }

            // Only a text with a word to spell is built anew; the rest is returned as it is.
            prepared ??= new StringBuilder(text.Length);
            prepared.Append(text, copied, match.Index - copied);
            copied = match.Index + match.Length;
            spelled++;
            var first = true;
            foreach (var letter in word)
            {
                if (char.IsLetter(letter) && Knows(new ReadOnlySpan<char>(in letter)))
                {
                    prepared.Append(first ? string.Empty : " ").Append(letter);
                    first = false;
                }
            }
        }

        return prepared is null ? text : prepared.Append(text, copied, text.Length - copied).ToString();
    }

    /// <summary>
    /// The words of text made by <see cref="SpokenText.ForVoice"/> that the lexicons lack, lower-cased, split as
    /// <see cref="Prepare"/> splits them, so that <c>voice lexicon-gaps</c> counts the words <see cref="Prepare"/> would
    /// spell out (docs/voice-speaking.md "The Speaking Voice").
    /// </summary>
    public IEnumerable<string> Unknown(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (Match match in Word().Matches(text))
        {
            if (!Knows(match.ValueSpan))
            {
                yield return match.Value.ToLowerInvariant();
            }
        }
    }

    /// <summary>Whether the text holds a word, so that the voice is never handed text of which nothing converts.</summary>
    public static bool HasWord(string text) => Word().IsMatch(text ?? string.Empty);
}
