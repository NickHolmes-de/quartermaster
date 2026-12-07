using System.Globalization;
using System.Text;
using Quartermaster.Logging;

namespace Quartermaster.Voice.Speaking;

/// <summary>
/// The words the voice has spelled out, each with the count of times, over every session, in
/// <c>spelled-words.txt</c> in the app's folder, so that it shows which words are worth an entry in
/// <c>game-lexicon.txt</c> (docs/voice-speaking.md "The Speaking Voice"). A line a word: the word lower-cased, a tab,
/// its count. The words are CIG's names and the LLM's text, so they stay in this file and never reach the log (DATA-5):
/// a read or write that fails is logged by the exception's type and method only (DATA-6), and speaking goes on. Used on
/// one thread at a time: loaded with the voice, then counted on the speaker's thread.
/// </summary>
public sealed class SpelledWords(string path, AppLog log)
{
    /// <summary>The list's file name in the app's folder.</summary>
    public const string FileName = "spelled-words.txt";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);

    // Set when the file could not be read, so that the counts in memory never overwrite the list on disk.
    private bool _unread;

    /// <summary>The words and their counts, as held in memory.</summary>
    public IReadOnlyDictionary<string, int> Counts => _counts;

    /// <summary>
    /// Reads the list into memory, as the voice loads. A line that can't be read is dropped, and so is a word
    /// <paramref name="lexicon"/> now holds, so that a word given an entry leaves the list; the file is then rewritten.
    /// A file that can't be read is left as it is, and nothing is written to it until a later load reads it.
    /// </summary>
    public void Load(Lexicon lexicon)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        _counts.Clear();
        _unread = false;
        var dropped = false;
        try
        {
            if (!File.Exists(path))
            {
                return;
            }

            foreach (var line in File.ReadLines(path, Utf8))
            {
                if (Parse(line) is not var (word, count) || lexicon.Knows(word))
                {
                    dropped = true;
                    continue;
                }

                dropped |= _counts.ContainsKey(word);
                Count(word, count);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            log.Warning($"The list of words spelled out can't be read, so it is left as it is until the app next starts: {AppLog.Describe(e)}");
            _counts.Clear();
            _unread = true;
            return;
        }

        if (dropped)
        {
            Write();
        }
    }

    /// <summary>Counts each word once for each time it was spelled out, and rewrites the file.</summary>
    public void Add(IEnumerable<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var added = false;
        foreach (var word in words)
        {
            Count(word, 1);
            added = true;
        }

        if (added && !_unread)
        {
            Write();
        }
    }

    /// <summary>Adds to a word's count, held at the largest an int holds.</summary>
    private void Count(string word, int count) =>
        _counts[word] = (int)Math.Min(int.MaxValue, (long)_counts.GetValueOrDefault(word) + count);

    /// <summary>A line's word and count; null for a line that can't be read.</summary>
    private static (string Word, int Count)? Parse(string line)
    {
        var tab = line.IndexOf('\t', StringComparison.Ordinal);
        if (tab <= 0
            || !int.TryParse(line.AsSpan(tab + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            || count <= 0)
        {
            return null;
        }

        var word = line[..tab];
        return word.Contains(' ', StringComparison.Ordinal) ? null : (word.ToLowerInvariant(), count);
    }

    /// <summary>
    /// Rewrites the file whole, to a temporary file that is then moved over the old one, so that a crash mid-write
    /// leaves the old list and not a torn one. The most spelled first.
    /// </summary>
    private void Write()
    {
        // One name, so that a file a crash left behind is overwritten by the next write and never piles up.
        var temporary = $"{path}.tmp";
        try
        {
            var text = new StringBuilder();
            foreach (var (word, count) in _counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal))
            {
                text.Append(word).Append('\t').Append(count.ToString(CultureInfo.InvariantCulture)).Append('\n');
            }

            File.WriteAllText(temporary, text.ToString(), Utf8);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Warning($"The list of words spelled out can't be written: {AppLog.Describe(e)}");
            try
            {
                File.Delete(temporary);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // The temporary file is left; the next write overwrites it.
            }
        }
    }
}
