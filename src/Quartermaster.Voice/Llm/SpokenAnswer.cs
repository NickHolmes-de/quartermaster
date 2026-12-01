using System.Text;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// An exchange's answer as it streams in, split into sentences, each checked (<see cref="NumberCheck"/>) before it is
/// queued to be spoken; the first that fails ends the answer with the "couldn't check" clip (CLOUD-10). In a round
/// that may yet call a tool, the sentences wait for the response's end, so that no preamble is spoken; in the last
/// round, which can call none, each is spoken as it is complete.
/// </summary>
/// <param name="say">Queues what the player hears.</param>
/// <param name="cutAt">Given the number or date that failed the check, as written; only <c>measure-llm</c> passes one.</param>
internal sealed class SpokenAnswer(NumberCheck check, Action<Saying> say, Action<string>? cutAt, bool speakAsItComes)
{
    private readonly StringBuilder _text = new();
    private readonly List<string> _held = [];

    /// <summary>The sentences spoken.</summary>
    public int Sentences { get; private set; }

    /// <summary>Whether a sentence failed the check, so that the rest of the answer was dropped.</summary>
    public bool Cut { get; private set; }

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

        var rest = _text.ToString().Trim();
        _text.Clear();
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
            Cut = true;
            say(new ClipSaying("couldnt_check"));
            cutAt?.Invoke(failed);
            return;
        }

        Sentences++;
        say(new TextSaying(sentence));
    }

    /// <summary>The first complete sentence, taken from the text: up to a stop followed by a space.</summary>
    private string? NextSentence()
    {
        for (var i = 0; i + 1 < _text.Length; i++)
        {
            if (_text[i] is '.' or '!' or '?' && char.IsWhiteSpace(_text[i + 1]))
            {
                var sentence = _text.ToString(0, i + 1).Trim();
                _text.Remove(0, i + 2);
                return sentence;
            }
        }

        return null;
    }
}
