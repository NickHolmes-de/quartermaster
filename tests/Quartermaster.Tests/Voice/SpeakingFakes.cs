using Quartermaster.Voice;
using Quartermaster.Voice.Recognition;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.Voice;

/// <summary>
/// Stands in for the playback device: keeps every sample written. While <see cref="Playing"/> is reset, a stream's
/// drain waits, as if it were still playing, until it is set or the stream is stopped.
/// </summary>
internal sealed class FakeAudioOutput : IAudioOutput
{
    private readonly Lock _gate = new();

    public ManualResetEventSlim Playing { get; } = new(true);

    public List<float> Samples { get; } = [];

    public int Opens { get; private set; }

    /// <summary>Set once a stream waits in its drain.</summary>
    public ManualResetEventSlim Draining { get; } = new(false);

    public bool Fail { get; set; }

    /// <summary>The device last given to <see cref="Use"/>.</summary>
    public string? Device { get; private set; }

    public void Use(string? device) => Device = device;

    public IAudioStream Open(int sampleRate)
    {
        if (Fail)
        {
            throw new AudioOutputException(unchecked((int)0x88890004));
        }

        lock (_gate)
        {
            Opens++;
        }

        return new Stream(this);
    }

    private sealed class Stream(FakeAudioOutput output) : IAudioStream
    {
        public void Write(ReadOnlySpan<float> samples, CancellationToken cancellation)
        {
            lock (output._gate)
            {
                output.Samples.AddRange(samples);
            }
        }

        public void Drain(CancellationToken cancellation)
        {
            output.Draining.Set();
            WaitHandle.WaitAny([output.Playing.WaitHandle, cancellation.WaitHandle]);
            cancellation.ThrowIfCancellationRequested();
        }

        public void Dispose()
        {
        }
    }
}

/// <summary>Stands in for Kokoro: each sentence gives one sample a letter, and is kept with what happened, in order.</summary>
internal sealed class FakeSynthesis(Lexicon words, List<string> events) : ISpeechSynthesis
{
    public int SampleRate => ClipFiles.SampleRate;

    public Lexicon Words { get; } = words;

    public bool Disposed { get; private set; }

    /// <summary>Run as each sentence is spoken, before its samples, so that a test can act part-way.</summary>
    public Action<string>? Speaking { get; set; }

    public void Speak(string sentence, SampleSink samples)
    {
        lock (events)
        {
            events.Add($"say {sentence}");
        }

        Speaking?.Invoke(sentence);
        samples(new float[sentence.Length]);
    }

    public void Dispose() => Disposed = true;
}

/// <summary>Stands in for the voice's files and its load.</summary>
internal sealed class FakeSynthesisLoader(Lexicon words, List<string> events) : ISynthesisLoader
{
    public bool Present { get; set; } = true;

    public int Loads { get; private set; }

    public FakeSynthesis? Voice { get; private set; }

    /// <summary>Run on each loaded voice, so that a test sets its hook.</summary>
    public Action<FakeSynthesis>? Loaded { get; set; }

    /// <summary>Thrown by each load, so that a test can make the load fail other than by a missing file.</summary>
    public Exception? Throws { get; set; }

    public bool FilesPresent() => Present;

    public ISpeechSynthesis Load()
    {
        if (Throws is { } thrown)
        {
            throw thrown;
        }

        if (!Present)
        {
            throw new SpeechLoadException(new SpeechModelMissing(), "model.onnx is missing");
        }

        Loads++;
        Voice = new FakeSynthesis(words, events);
        Loaded?.Invoke(Voice);
        return Voice;
    }
}
