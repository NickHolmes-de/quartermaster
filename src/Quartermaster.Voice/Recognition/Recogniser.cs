using System.Globalization;
using Quartermaster.Logging;
using Quartermaster.Voice.Phrases;

namespace Quartermaster.Voice.Recognition;

/// <summary>
/// What <see cref="PushToTalk"/> hands a clip to: loaded at switch-on and freed at switch-off, so that a test stands in
/// for the speech-to-text and its matching.
/// </summary>
public interface IClipRecogniser
{
    /// <summary>Checks the files and loads the model; null when it is loaded, or else the problem that leaves voice off.</summary>
    VoiceStatus? Load();

    /// <summary>
    /// Recognises a clip, on a worker thread; the samples are valid only until it returns. <paramref name="releasedAt"/>
    /// is the button's release, as the clock's timestamp.
    /// </summary>
    void Recognise(ReadOnlyMemory<float> clip, long releasedAt);

    /// <summary>
    /// Frees the model now, or, while a clip is with it, once that clip is done, without waiting for it; that clip is
    /// then dropped, not handed on.
    /// </summary>
    void Unload();
}

/// <summary>
/// Turns a clip into text and matches it against the phrases (docs/voice.md "Matching"), handing what was said to
/// <c>heard</c>. The text is held in memory only, until it is handed on (DATA-19): the log names the times, the count
/// of parts and each command matched by its name, never the words.
/// </summary>
/// <remarks>
/// One lock guards the model and whether a clip is with it, held only briefly, so that <see cref="Unload"/> never waits
/// for a clip: the model is then freed by the clip's worker once it is done (docs/app.md "Shutting Down").
/// </remarks>
public sealed class Recogniser(ISpeechLoader loader, Action<Utterance> heard, TimeProvider time, AppLog log) : IClipRecogniser
{
    private readonly Lock _gate = new();
    private ISpeechToText? _speech;

    // Raised by each Unload, so that a clip recognised across a switch-off is dropped.
    private int _generation;

    // Whether a clip is with the model, and whether it is to be freed once that clip is done.
    private bool _busy;
    private bool _freeWhenDone;

    public VoiceStatus? Load()
    {
        lock (_gate)
        {
            if (_speech is not null)
            {
                // A switch-on while the clip of the last switch-off is still with the model keeps the model.
                _freeWhenDone = false;
                return null;
            }

            var start = time.GetTimestamp();
            try
            {
                _speech = loader.Load();
            }
            catch (SpeechLoadException e)
            {
                log.Warning($"Voice was left off, since the speech-to-text can't be loaded: {e.Message}");
                return e.Problem switch
                {
                    SpeechProblem.LibraryMissing => new SpeechLibraryMissing(),
                    SpeechProblem.ModelMissing => new SpeechModelMissing(),
                    SpeechProblem.FileFailedCheck => new SpeechFileFailedCheck(),
                    _ => new SpeechModelFailed(),
                };
            }

            log.Info(string.Create(CultureInfo.InvariantCulture, $"The speech model loaded in {Milliseconds(start)} ms"));
            return null;
        }
    }

    /// <summary>
    /// Recognises a clip, outside the lock, and hands what it said on, inside it, unless voice was switched off
    /// meanwhile, so that a clip recognised across a switch-off is never carried out, even after voice is switched on
    /// again (docs/voice.md "One Exchange"). <c>heard</c> only posts, so the lock is held no longer for it.
    /// </summary>
    public void Recognise(ReadOnlyMemory<float> clip, long releasedAt)
    {
        ISpeechToText speech;
        int generation;
        lock (_gate)
        {
            if (_speech is null || _freeWhenDone)
            {
                return;
            }

            speech = _speech;
            generation = _generation;
            _busy = true;
        }

        ISpeechToText? free = null;
        try
        {
            var text = speech.Transcribe(clip.Span);
            var toText = Milliseconds(releasedAt);
            var utterance = PhraseMatcher.Match(text);
            if (utterance is Unmatched unmatched)
            {
                utterance = unmatched with { ReleasedAt = releasedAt };
            }

            var toCommands = Milliseconds(releasedAt);
            log.Info(string.Create(CultureInfo.InvariantCulture, $"Recognised {toText} ms after the release, matched {toCommands} ms after: {Describe(utterance)}"));
            lock (_gate)
            {
                if (generation == _generation)
                {
                    heard(utterance);
                }
                else
                {
                    log.Info("A clip recognised as voice switched off was dropped");
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _busy = false;
                if (_freeWhenDone)
                {
                    (free, _speech, _freeWhenDone) = (_speech, null, false);
                }
            }

            Free(free);
        }
    }

    public void Unload()
    {
        ISpeechToText? free = null;
        lock (_gate)
        {
            _generation++;
            if (_busy)
            {
                _freeWhenDone = _speech is not null;
            }
            else
            {
                (free, _speech) = (_speech, null);
            }
        }

        Free(free);
    }

    private void Free(ISpeechToText? speech)
    {
        if (speech is not null)
        {
            speech.Dispose();
            log.Info("The speech model was freed");
        }
    }

    /// <summary>What the log may say of an utterance: its parts' count and the names of what matched, never its words.</summary>
    internal static string Describe(Utterance utterance) => utterance switch
    {
        NoSpeech => "no speech, dropped",
        HeardCommands c => string.Create(CultureInfo.InvariantCulture, $"parts {c.Phrases.Count}, commands {string.Join(", ", c.Phrases.Select(p => p.Name))}"),
        HeardWholePhrase w => $"the phrase {w.Phrase.Name}",
        Unmatched u => string.Create(CultureInfo.InvariantCulture, $"parts {u.Parts}, matched nothing, handed on"),
    };

    private long Milliseconds(long since) => (long)time.GetElapsedTime(since).TotalMilliseconds;
}
