using System.Text;
using Quartermaster.Text;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// An exchange's answer as it streams in, split into sentences, each checked (<see cref="NumberCheck"/>) before it is
/// queued to be spoken; the first that fails ends the answer with the "couldn't check" clip (CLOUD-10). In a round
/// that may yet call a tool, the sentences wait for the response's end, so that no preamble is spoken; in the last
/// round, which can call none, each is spoken as it is complete.
/// </summary>
/// <param name="say">Queues what the player hears.</param>
/// <param name="cutAt">Given the number or date that failed the check, as written, its kind and its sentence; only <c>measure-llm</c> passes one.</param>
/// <param name="exchange">
/// The exchange's token, which each sentence and the "couldn't check" clip carry, so that the speaker drops what is
/// still queued once the player has moved on (docs/voice-llm.md "One Exchange").
/// </param>
internal sealed class SpokenAnswer(NumberCheck check, Action<Saying> say, Action<CheckCut>? cutAt, bool speakAsItComes, CancellationToken exchange)
{
    private readonly StringBuilder _text = new();
    private readonly List<string> _held = [];

    // Where the next scan for a sentence's end starts: every character before it was judged and ends none. It may be a
    // "No." whose stop waits on the next piece (Sentence.WaitsAt).
    private int _scanned;

    /// <summary>The sentences spoken.</summary>
    public int Sentences { get; private set; }

    /// <summary>Whether a sentence failed the check, so that the rest of the answer was dropped.</summary>
    public bool Cut => CutAt is not null;

    /// <summary>The kind of the figure that failed the check, which the app's log may name; null while none has.</summary>
    public FigureKind? CutAt { get; private set; }

    /// <summary>Takes a piece of the text as it streams in.</summary>
    public void Take(string piece)
    {
        _text.Append(piece);
        while (NextSentence() is { } sentence)
        {
            if (speakAsItComes)
            {
                Speak(sentence);
            }
            else
            {
                _held.Add(sentence);
            }
        }
    }

    /// <summary>The response's end: speaks the sentences held and the rest of the text.</summary>
    public void Finish()
    {
        foreach (var sentence in _held)
        {
            Speak(sentence);
        }

        while (NextSentence(final: true) is { } sentence)
        {
            Speak(sentence);
        }

        var rest = _text.ToString().Trim();
        _text.Clear();
        _scanned = 0;
        if (rest.Length > 0)
        {
            Speak(rest);
        }
    }

    private void Speak(string sentence)
    {
        if (Cut)
        {
            return;
        }

        if (check.FirstFailure(sentence) is { } failed)
        {
            CutAt = failed.Kind;
            say(new ClipSaying(ClipTable.CouldntCheck, StillDue: () => !exchange.IsCancellationRequested));
            cutAt?.Invoke(new CheckCut(failed.Written, failed.Kind, sentence));
            return;
        }

        Sentences++;
        say(new TextSaying(sentence, Exchange: exchange));
    }

    /// <summary>
    /// The first complete sentence, taken from the text: up to where <see cref="Sentence.EndsAt"/> says it ends. The
    /// scan goes on from where the last one stopped, so that a long sentence is not read again for each piece. Until
    /// the response's end (<paramref name="final"/>), a stop that waits on the character after its space
    /// (<see cref="Sentence.WaitsAt"/>) is judged with the next piece, so that "No. 3" is not ended at its stop before
    /// the digit has come.
    /// </summary>
    private string? NextSentence(bool final = false)
    {
        Span<char> window = stackalloc char[6];
        for (var i = _scanned; i + 1 < _text.Length; i++)
        {
            if (_text[i] is not ('.' or '!' or '?'))
            {
                continue;
            }

            // EndsAt reads three characters before the stop and two after it, so a window of those is copied.
            var from = Math.Max(i - 3, 0);
            var count = Math.Min(i + 3, _text.Length) - from;
            _text.CopyTo(from, window, count);
            if (!final && Sentence.WaitsAt(window[..count], i - from))
            {
                _scanned = i;
                return null;
            }

            if (Sentence.EndsAt(window[..count], i - from))
            {
                var sentence = _text.ToString(0, i + 1).Trim();
                _text.Remove(0, i + 2);
                _scanned = 0;
                return sentence;
            }
        }

        // The last character is checked again with the next piece's first.
        _scanned = Math.Max(_text.Length - 1, 0);
        return null;
    }
}
