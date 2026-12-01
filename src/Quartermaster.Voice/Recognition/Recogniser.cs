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

    /// <summary>Frees the model, once a clip being recognised is done.</summary>
    void Unload();
}

/// <summary>
/// Turns a clip into text and matches it against the phrases (docs/voice.md "Matching"), handing what was said to
/// <c>heard</c>. The text is held in memory only, until it is handed on (DATA-19): the log names the times, the count
/// of parts and each command matched by its name, never the words.
/// </summary>
/// <remarks>One lock keeps the model from being freed while a clip is with it.</remarks>
public sealed class Recogniser(ISpeechLoader loader, Action<Utterance> heard, TimeProvider time, AppLog log) : IClipRecogniser
{
    private readonly Lock _gate = new();
    private ISpeechToText? _speech;

    public VoiceStatus? Load()
    {
        lock (_gate)
        {
            if (_speech is not null)
            {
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
    /// Recognises a clip and hands what it said on, inside the lock, so that <see cref="Unload"/> returns only once a
    /// clip recognised during a switch-off has been handed on, with that switch-off's voice session (docs/voice.md "One
    /// Exchange"). <c>heard</c> only posts, so the lock is held no longer for it.
    /// </summary>
    public void Recognise(ReadOnlyMemory<float> clip, long releasedAt)
    {
        lock (_gate)
        {
            if (_speech is not { } speech)
            {
                return;
            }

            var text = speech.Transcribe(clip.Span);
            var toText = Milliseconds(releasedAt);
            var utterance = PhraseMatcher.Match(text);
            if (utterance is Unmatched unmatched)
            {
                utterance = unmatched with { ReleasedAt = releasedAt };
            }

            var toCommands = Milliseconds(releasedAt);
            log.Info(string.Create(CultureInfo.InvariantCulture, $"Recognised {toText} ms after the release, matched {toCommands} ms after: {Describe(utterance)}"));
            heard(utterance);
        }
    }

    public void Unload()
    {
        lock (_gate)
        {
            if (_speech is null)
            {
                return;
            }

            _speech.Dispose();
            _speech = null;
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
