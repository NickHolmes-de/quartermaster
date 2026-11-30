using System.Text;
using System.Text.RegularExpressions;

namespace Quartermaster.Voice.Speaking;

/// <summary>
/// The words the voice knows: Kokoro's British English lexicon and the game's own (ADR 0015). The voice skips a word
/// in neither without a sound, and names it on its standard error, so each word is looked up here first, and one in
/// neither is spelled out letter by letter. The count of words spelled is logged, never a word, since it can be text
/// from the game (ADR 0015 "No word is skipped silently").
/// </summary>
public sealed partial class Lexicon
{
    private readonly HashSet<string> _words;

    public Lexicon(IEnumerable<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        _words = new HashSet<string>(words.Select(w => w.ToLowerInvariant()), StringComparer.Ordinal);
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
        return _words.Contains(word.ToLowerInvariant());
    }

    /// <summary>
    /// Text made by <see cref="SpokenText.ForVoice"/> with every word the lexicons lack spelled out, a letter a word.
    /// A letter that is no word of the lexicons either is left out, so that nothing reaches the voice that it would
    /// skip. <paramref name="spelled"/> is the count of words spelled out.
    /// </summary>
    public string Prepare(string text, out int spelled)
    {
        ArgumentNullException.ThrowIfNull(text);
        var count = 0;
        var prepared = Word().Replace(text, match =>
        {
            if (Knows(match.Value))
            {
                return match.Value;
            }

            count++;
            var letters = match.Value.Where(char.IsLetter).Select(c => c.ToString()).Where(Knows);
            return string.Join(' ', letters);
        });
        spelled = count;
        return prepared;
    }

    /// <summary>Whether the text holds a word, so that the voice is never handed text of which nothing converts.</summary>
    public static bool HasWord(string text) => Word().IsMatch(text ?? string.Empty);
}
