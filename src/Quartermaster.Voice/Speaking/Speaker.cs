using System.Globalization;
using Quartermaster.Logging;
using Quartermaster.Voice.Recognition;

namespace Quartermaster.Voice.Speaking;

/// <summary>What is said, in the order it goes first (docs/voice.md "The Rules").</summary>
public enum SpeechPriority
{
    /// <summary>What answers the player's own utterance: a clip, the tone, or an answer.</summary>
    Answer,

    /// <summary>A callout, which waits for the end of an answer and plays between two sentences of a debrief.</summary>
    Callout,

    /// <summary>A debrief, which lets a callout or an answer in between its sentences.</summary>
    Debrief,
}


/// <summary>
/// A prerecorded clip of <see cref="ClipTable"/>. <paramref name="StillDue"/>, for a callout, is asked just before it
/// plays, and the clip is dropped when its condition no longer holds.
/// </summary>
/// <param name="Ended">
/// Called once the clip is done with: true when its own samples began to play, and it then ended or was cut off by a
/// press; false when a system sound stood in for it, it was dropped, or the speaker was off. It is called on the
/// speaker's thread, or on the caller's for a clip dropped from the queue or never queued, so that a destructive
/// command's question can time its confirmation from the clip's end (docs/voice.md "Destructive Actions").
/// </param>
public sealed record ClipSaying(string Clip, SpeechPriority Priority = SpeechPriority.Answer, Func<bool>? StillDue = null, Action<bool>? Ended = null);

/// <summary>The acknowledgement tone, for a command sent.</summary>
public sealed record ToneSaying;

/// <summary>Dynamic text, spoken through the voice: an answer or a debrief. It is held only until it is spoken.</summary>
/// <param name="Exchange">
/// For an answer, the token of the exchange it answers, so that a sentence still queued once the player has moved on
/// is dropped (docs/voice.md "One Exchange"); none for a debrief.
/// </param>
public sealed record TextSaying(string Text, SpeechPriority Priority = SpeechPriority.Answer, CancellationToken Exchange = default)
{
    /// <summary>The text is never shown, so that no log or exception's message can carry it (DATA-19).</summary>
    public override string ToString() => $"TextSaying {{ Priority = {Priority} }}";
}

/// <summary>
/// Something the app says: a case of its own for a clip, the tone and dynamic text, so that a new case is a compile
/// error until the speaker plays it.
/// </summary>
public union Saying(ClipSaying, ToneSaying, TextSaying)
{
    /// <summary>Its place in the queue: the tone answers the player.</summary>
    public SpeechPriority Priority => this switch
    {
        ClipSaying clip => clip.Priority,
        ToneSaying => SpeechPriority.Answer,
        TextSaying text => text.Priority,
    };
}

/// <summary>
/// The one queue everything the app says goes through, on a thread of its own from voice's load to the app's exit
/// (docs/voice.md "The Rules", ADR 0015). One thing plays at a time: an answer first, then a callout, then a debrief,
/// which lets the others in between its sentences. Nothing starts while a push-to-talk button is held, and a press stops what plays at once
/// and drops it. A callout that waited 30 seconds, or whose condition is gone, is dropped. Dynamic text is made ready
/// (<see cref="SpokenText"/>), checked word by word against the voice's lexicons, and spoken sentence by sentence as
/// the voice makes it. The voice is loaded on a worker thread as the queue starts, and freed only at the exit, since
/// freeing it gives back none of its memory (ADR 0017). A clip that is missing has a Windows system sound stand in for
/// it, and text the voice can't speak is not spoken. The log names clips and counts, never a word of the text (DATA-19).
/// </summary>
/// <param name="standIn">Plays the system sound that stands in for a missing clip, given the clip's name.</param>
/// <param name="spelledWords">
/// The list of the words spelled out, loaded with the voice and counted as each text is made ready; none keeps no list.
/// </param>
public sealed class Speaker(IAudioOutput output, ISynthesisLoader voiceLoader, ClipFiles clips, Action<string> standIn, TimeProvider time, AppLog log, SpelledWords? spelledWords = null) : IDisposable
{
    /// <summary>The longest a callout waits to play.</summary>
    public static readonly TimeSpan CalloutWait = TimeSpan.FromSeconds(30);

    private readonly Lock _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly ManualResetEventSlim _quiet = new(true);
    private readonly List<(Saying Saying, long QueuedAt)> _queue = [];
    private readonly Dictionary<string, float[]?> _clips = new(StringComparer.Ordinal);

    private Thread? _thread;
    private bool _running;
    private bool _disposed;
    private bool _held;
    private CancellationTokenSource? _current;

    // What plays: within a debrief, what plays between two of its sentences.
    private Saying? _playing;

    private ISpeechSynthesis? _voice;
    private Task<ISpeechSynthesis?>? _loading;

    private bool _clipsMissing;
    private bool _voiceMissing;

    /// <summary>Raised on any thread when <see cref="ClipsMissing"/> or <see cref="VoiceMissing"/> changes.</summary>
    public event Action? NotesChanged;

    /// <summary>Whether a clip was missing or stale at the start, so that a system sound stands in for it.</summary>
    public bool ClipsMissing
    {
        get
        {
            lock (_gate)
            {
                return _clipsMissing;
            }
        }
    }

    /// <summary>Whether the voice's files were missing at the start, or the voice failed to load, so that no text is spoken.</summary>
    public bool VoiceMissing
    {
        get
        {
            lock (_gate)
            {
                return _voiceMissing;
            }
        }
    }

    /// <summary>
    /// Starts the queue's thread, as voice loads with the app, checks the clips and that the voice's files are there, and
    /// starts loading the voice when they are, so that the first text finds it ready. The queue then runs until the app
    /// exits (<see cref="Dispose"/>); a second start, or one after it, does nothing.
    /// </summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_running || _disposed)
            {
                return;
            }

            _running = true;
            _held = false;
        }

        var stale = clips.Stale();
        if (stale.Count > 0)
        {
            log.Info($"Clips missing, so a system sound stands in for them: {string.Join(", ", stale.Select(c => c.Name))}");
        }

        var voiceMissing = !voiceLoader.FilesPresent();
        if (voiceMissing)
        {
            log.Info("The speaking voice's files are missing, so no answer or debrief can be spoken");
        }

        SetNotes(stale.Count > 0, voiceMissing);
        if (!voiceMissing)
        {
            lock (_gate)
            {
                _loading ??= Task.Run(LoadVoice);
            }
        }

        _thread = new Thread(Run) { IsBackground = true, Name = "Speaker" };
        _thread.Start();
    }

    /// <summary>
    /// Stops what plays and drops what waits, and nothing starts again, without waiting for anything, so that the
    /// shutdown's first step silences the app at once and leaves the waits to <see cref="Dispose"/> (docs/app.md
    /// "Shutting Down").
    /// </summary>
    public void Silence()
    {
        List<(Saying Saying, long QueuedAt)> dropped;
        lock (_gate)
        {
            dropped = [.. _queue];
            _queue.Clear();
            _held = true;
            _current?.Cancel();
        }

        Dropped(dropped);
    }

    /// <summary>Tells each clip dropped from the queue that it will not play.</summary>
    private static void Dropped(List<(Saying Saying, long QueuedAt)> dropped)
    {
        foreach (var (saying, _) in dropped)
        {
            if (saying.Value is ClipSaying { Ended: { } ended })
            {
                ended(false);
            }
        }
    }

    /// <summary>
    /// At the app's exit: stops what plays, drops what waits, ends the thread, waits for the voice's load and frees the
    /// voice and the clips. Called once off the dispatcher by the shutdown, since its waits can take seconds, and again
    /// as the app is disposed, which then does nothing; nothing starts the speaker after it.
    /// </summary>
    public void Dispose()
    {
        Task<ISpeechSynthesis?>? loading;
        List<(Saying Saying, long QueuedAt)> dropped;
        bool wasRunning;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            wasRunning = _running;
            _running = false;
            dropped = [.. _queue];
            _queue.Clear();
            _current?.Cancel();
            loading = _loading;
        }

        if (wasRunning)
        {
            Dropped(dropped);
            _wake.Set();
            _thread?.Join();
            _thread = null;
            try
            {
                loading?.Wait();
            }
            catch (AggregateException e)
            {
                // A faulted load must not cut the shutdown's steps after this one short (#208).
                log.Error("Loading the speaking voice failed", e.InnerException ?? e);
            }

            FreeVoice();
            _clips.Clear();
        }

        lock (_gate)
        {
            _quiet.Set();
        }

        _wake.Dispose();
        _quiet.Dispose();
    }

    /// <summary>Queues something to say; nothing while the queue is stopped, and a clip is then told it did not play.</summary>
    public void Say(Saying saying)
    {
        bool queued;
        lock (_gate)
        {
            queued = _running;
            if (queued)
            {
                _queue.Add((saying, time.GetTimestamp()));
                _quiet.Reset();
            }
        }

        if (!queued)
        {
            Dropped([(saying, 0)]);
            return;
        }

        _wake.Set();
    }

    /// <summary>
    /// A push-to-talk button pressed or released: while one is held nothing starts, and a press stops what plays at
    /// once, which is then dropped. True when a press found an answer of an exchange not yet ended playing or waiting,
    /// so that a "cancel" spoken in it is answered as one even when the exchange had ended of itself (docs/voice.md
    /// "One Exchange").
    /// </summary>
    public bool Hold(bool held)
    {
        var cut = false;
        lock (_gate)
        {
            // A release the button's reader delivers after the exit finds nothing to wake.
            if (_disposed)
            {
                return false;
            }

            _held = held;
            if (held)
            {
                cut = (_playing is { } playing && IsLiveAnswer(playing)) || _queue.Exists(q => IsLiveAnswer(q.Saying));
                _current?.Cancel();
            }
        }

        if (!held)
        {
            _wake.Set();
        }

        return cut;
    }

    /// <summary>Whether a saying is an answer whose exchange has not yet ended, so that it would still be spoken.</summary>
    private static bool IsLiveAnswer(Saying saying) =>
        saying.Value is TextSaying { Exchange: { CanBeCanceled: true, IsCancellationRequested: false } };

    /// <summary>Waits until nothing plays or waits; false when it timed out. After the exit nothing plays.</summary>
    public bool WaitUntilQuiet(TimeSpan timeout)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return true;
            }
        }

        return _quiet.Wait(timeout);
    }

    private void Run()
    {
        while (true)
        {
            (Saying Saying, long QueuedAt)? next;
            CancellationToken token;
            lock (_gate)
            {
                if (!_running)
                {
                    return;
                }

                next = _held ? null : Take(SpeechPriority.Debrief);
                if (next is null)
                {
                    if (_queue.Count == 0)
                    {
                        _quiet.Set();
                    }

                    token = CancellationToken.None;
                }
                else
                {
                    _current = new CancellationTokenSource();
                    token = _current.Token;
                }
            }

            if (next is not { } item)
            {
                _wake.WaitOne();
                continue;
            }

            try
            {
                Play(item.Saying, item.QueuedAt, token);
            }
            catch (OperationCanceledException)
            {
                log.Info($"What played was stopped by a press, and dropped: {Describe(item.Saying)}");
            }
            catch (AudioOutputException e)
            {
                log.Warning($"Playback failed: {e.Message}");
            }
            catch (Exception e)
            {
                // Any other failure ends only this saying, so that the queue goes on, as the dispatcher does (#208).
                log.Error($"Speaking failed, so this was dropped: {Describe(item.Saying)}", e);
            }
            finally
            {
                lock (_gate)
                {
                    _current?.Dispose();
                    _current = null;
                }
            }
        }
    }

    /// <summary>Takes the first of the most urgent sayings waiting, of <paramref name="lowest"/> priority or higher.</summary>
    private (Saying Saying, long QueuedAt)? Take(SpeechPriority lowest)
    {
        var best = -1;
        for (var i = 0; i < _queue.Count; i++)
        {
            if (_queue[i].Saying.Priority <= lowest && (best < 0 || _queue[i].Saying.Priority < _queue[best].Saying.Priority))
            {
                best = i;
            }
        }

        if (best < 0)
        {
            return null;
        }

        var taken = _queue[best];
        _queue.RemoveAt(best);
        return taken;
    }

    private void Play(Saying saying, long queuedAt, CancellationToken token)
    {
        Action play = saying switch
        {
            ClipSaying clip => () => PlayClip(clip, queuedAt, token),
            ToneSaying => () =>
            {
                PlaySamples(Tone.AtClipRate.Span, ClipFiles.SampleRate, token);
                log.Info("The tone played");
            },
            TextSaying text => () => Speak(text, token),
        };
        Saying? outer;
        lock (_gate)
        {
            outer = _playing;
            _playing = saying;
        }

        try
        {
            play();
        }
        finally
        {
            lock (_gate)
            {
                _playing = outer;
            }
        }
    }

    /// <summary>
    /// Plays a clip, unless it is a callout that waited too long or whose condition is gone, and then tells its
    /// <see cref="ClipSaying.Ended"/> whether its own samples began to play, whether it ended, was cut off or failed.
    /// </summary>
    private void PlayClip(ClipSaying clip, long queuedAt, CancellationToken token)
    {
        var began = false;
        try
        {
            if (clip.Priority == SpeechPriority.Callout && time.GetElapsedTime(queuedAt) > CalloutWait)
            {
                log.Info($"The callout {clip.Clip} was dropped, since it waited too long");
                return;
            }

            if (clip.StillDue is { } due && !due())
            {
                log.Info($"The clip {clip.Clip} was dropped, since its condition is gone");
                return;
            }

            if (Samples(clip.Clip) is not { } samples)
            {
                log.Info($"A system sound stood in for the clip {clip.Clip}");
                standIn(clip.Clip);
                return;
            }

            began = true;
            PlaySamples(samples, ClipFiles.SampleRate, token);
            log.Info($"The clip {clip.Clip} played");
        }
        finally
        {
            clip.Ended?.Invoke(began);
        }
    }

    /// <summary>A clip's samples, loaded once; null when it is missing or stale.</summary>
    private float[]? Samples(string name)
    {
        if (!_clips.TryGetValue(name, out var samples))
        {
            samples = ClipTable.Find(name) is null ? null : clips.Load(name);
            _clips[name] = samples;
        }

        return samples;
    }

    private void PlaySamples(ReadOnlySpan<float> samples, int rate, CancellationToken token)
    {
        using var stream = output.Open(rate);
        stream.Write(samples, token);
        stream.Drain(token);
    }

    /// <summary>
    /// Speaks text sentence by sentence as the voice makes it, so that the first is heard while the rest is made. A
    /// debrief lets what is more urgent play between two of its sentences, and then goes on.
    /// </summary>
    private void Speak(TextSaying text, CancellationToken token)
    {
        if (text.Exchange.IsCancellationRequested)
        {
            log.Info("An answer's text was dropped, since its exchange had ended");
            return;
        }

        if (Voice() is not { } voice)
        {
            log.Info("Text was not spoken, since the speaking voice is not there");
            return;
        }

        var ready = SpokenText.ForVoice(text.Text);
        var prepared = voice.Words.Prepare(ready, out var spelled);
        try
        {
            SpeakSentences(text, voice, prepared, spelled, token);
        }
        finally
        {
            // Once the text has been spoken or cut off, so that the file's write never holds up the first sentence;
            // only a text with a word spelled out is split again, so that the rest costs nothing more.
            if (spelled > 0)
            {
                spelledWords?.Add(voice.Words.Unknown(ready));
            }
        }
    }

    private void SpeakSentences(TextSaying text, ISpeechSynthesis voice, string prepared, int spelled, CancellationToken token)
    {
        var sentences = SpokenText.Sentences(prepared).Where(Lexicon.HasWord).ToList();
        var start = time.GetTimestamp();
        using (var stream = output.Open(voice.SampleRate))
        {
            foreach (var sentence in sentences)
            {
                voice.Speak(sentence, chunk =>
                {
                    if (token.IsCancellationRequested)
                    {
                        return false;
                    }

                    stream.Write(chunk, token);
                    return true;
                });
                token.ThrowIfCancellationRequested();
                if (text.Priority == SpeechPriority.Debrief && Waiting(SpeechPriority.Callout))
                {
                    stream.Drain(token);
                    PlayWaiting(token);
                }
            }

            stream.Drain(token);
        }

        log.Info(string.Create(CultureInfo.InvariantCulture, $"Spoke {sentences.Count} sentences of {text.Priority} text in {(long)time.GetElapsedTime(start).TotalMilliseconds} ms, {spelled} words spelled out"));
    }

    /// <summary>Plays what waits that is more urgent than a debrief, between two of its sentences.</summary>
    private void PlayWaiting(CancellationToken token)
    {
        while (true)
        {
            (Saying Saying, long QueuedAt)? next;
            lock (_gate)
            {
                next = Take(SpeechPriority.Callout);
            }

            if (next is not { } item)
            {
                return;
            }

            Play(item.Saying, item.QueuedAt, token);
        }
    }

    private bool Waiting(SpeechPriority lowest)
    {
        lock (_gate)
        {
            return _queue.Exists(q => q.Saying.Priority <= lowest);
        }
    }

    /// <summary>
    /// The voice, waiting for it while it loads; loaded again when it could not be at the start, so that a file the
    /// player has placed since is found. Null when it can't be.
    /// </summary>
    private ISpeechSynthesis? Voice()
    {
        Task<ISpeechSynthesis?> loading;
        lock (_gate)
        {
            if (_voice is { } voice)
            {
                return voice;
            }

            loading = _loading ??= Task.Run(LoadVoice);
        }

        return loading.GetAwaiter().GetResult();
    }

    private ISpeechSynthesis? LoadVoice()
    {
        var start = time.GetTimestamp();
        ISpeechSynthesis? voice = null;
        try
        {
            voice = voiceLoader.Load();
        }
        catch (SpeechLoadException e)
        {
            log.Warning($"The speaking voice can't be loaded: {e.Message}");
        }
        catch (Exception e)
        {
            // Any other failure leaves the voice missing too, so that the load never faults and Dispose never throws.
            log.Error("The speaking voice failed to load", e);
        }

        if (voice is not null && spelledWords is not null)
        {
            // Before the voice is handed out, so that no text is counted before the list is read.
            try
            {
                spelledWords.Load(voice.Words);
            }
            catch (Exception e)
            {
                // A list that can't be loaded never costs the voice.
                log.Error("The list of words spelled out failed to load", e);
            }
        }

        bool running;
        lock (_gate)
        {
            running = _running;
            _loading = null;
            if (running)
            {
                _voice = voice;
            }
        }

        if (!running)
        {
            voice?.Dispose();
            return null;
        }

        if (voice is not null)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"The speaking voice loaded in {(long)time.GetElapsedTime(start).TotalMilliseconds} ms"));
        }

        SetNotes(ClipsMissing, voice is null);
        return voice;
    }

    private void FreeVoice()
    {
        ISpeechSynthesis? voice;
        lock (_gate)
        {
            voice = _voice;
            _voice = null;
        }

        if (voice is not null)
        {
            voice.Dispose();
            log.Info("The speaking voice was freed");
        }
    }

    private void SetNotes(bool clipsMissing, bool voiceMissing)
    {
        lock (_gate)
        {
            if (_clipsMissing == clipsMissing && _voiceMissing == voiceMissing)
            {
                return;
            }

            _clipsMissing = clipsMissing;
            _voiceMissing = voiceMissing;
        }

        NotesChanged?.Invoke();
    }

    /// <summary>What the log may say of a saying: a clip's name, or the kind of text, never its words.</summary>
    private static string Describe(Saying saying) => saying switch
    {
        ClipSaying clip => $"the clip {clip.Clip}",
        ToneSaying => "the tone",
        TextSaying text => $"{text.Priority} text",
    };
}
