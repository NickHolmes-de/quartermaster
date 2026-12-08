using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// The conversation's history (docs/overlay.md "The History"): every line the voice panel shows but the passing stages,
/// held in the background app's memory alone, so that it lasts while the UI comes and goes with the game and is gone
/// when the app exits. It is never written to a file or a log (DATA-19, ADR 0053). Bounded (DATA-28): at most
/// <see cref="MostLines"/> lines, and the oldest dropped until the history written as its
/// <see cref="AppMessage.Conversation"/> is at most <see cref="MostBytes"/>, so that its memory stays flat and the whole
/// fits one pipe message however its text is escaped; a line longer than <see cref="LongestLine"/> characters is cut
/// there. Each line's length as written is worked out once, as it is added, and the history's is their sum, so that a
/// line costs the same however full the history is. Used on the dispatcher only.
/// </summary>
internal sealed class ConversationHistory
{
    /// <summary>The most lines it holds.</summary>
    public const int MostLines = 200;

    /// <summary>
    /// The most bytes of JSON the whole history is written as, under the pipe's bound of 64 KiB with room for the
    /// message's frame.
    /// </summary>
    public const int MostBytes = 56 * 1024;

    /// <summary>The most characters a line holds, cut there, as no answer or debrief comes near it.</summary>
    public const int LongestLine = 2000;

    // The message's own bytes with no line: its type and the empty list.
    private static readonly int s_empty = MessageLength.Of(new AppMessage.Conversation([]));

    private readonly List<AppMessage.ConversationLine> _lines = [];
    private readonly Queue<int> _lengths = new();
    private int _linesBytes;

    /// <summary>The lines held, oldest first.</summary>
    public IReadOnlyList<AppMessage.ConversationLine> Lines => _lines;

    /// <summary>The history as the message that sends it whole.</summary>
    public AppMessage.Conversation Message => new([.. _lines]);

    /// <summary>The bytes of JSON <see cref="Message"/> is written as: its own, each line's, and a comma between two.</summary>
    public int Bytes => s_empty + _linesBytes + Math.Max(_lines.Count - 1, 0);

    /// <summary>
    /// <paramref name="text"/> cut at <see cref="LongestLine"/> characters, never between the two halves of a surrogate
    /// pair, so that the line stays valid text.
    /// </summary>
    public static string Cut(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length <= LongestLine)
        {
            return text;
        }

        var length = char.IsHighSurrogate(text[LongestLine - 1]) ? LongestLine - 1 : LongestLine;
        return text[..length];
    }

    /// <summary>
    /// Adds <paramref name="line"/>, its text already cut (<see cref="Cut"/>), and drops the oldest until the bounds hold.
    /// </summary>
    public void Add(AppMessage.ConversationLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var length = MessageLength.OfLine(line);
        _lines.Add(line);
        _lengths.Enqueue(length);
        _linesBytes += length;
        while (_lines.Count > MostLines || (_lines.Count > 1 && Bytes > MostBytes))
        {
            _lines.RemoveAt(0);
            _linesBytes -= _lengths.Dequeue();
        }
    }
}
