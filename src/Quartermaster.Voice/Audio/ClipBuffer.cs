namespace Quartermaster.Voice.Audio;

/// <summary>
/// The one buffer a push-to-talk clip is captured into (docs/voice.md "The Audio"): 15 seconds at 16 kHz, allocated
/// when voice is switched on, as the 32-bit floats the speech-to-text takes, in memory only (DATA-18). It is not
/// thread-safe: <see cref="PushToTalk"/> guards it.
/// </summary>
internal sealed class ClipBuffer
{
    /// <summary>The rate the microphone delivers and the speech-to-text takes.</summary>
    public const int SampleRate = 16_000;

    /// <summary>The longest clip, 15 seconds (DATA-14).</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    /// <summary>The samples of <see cref="Limit"/>: 240,000.</summary>
    public const int Capacity = SampleRate * 15;

    private readonly float[] _samples = new float[Capacity];

    /// <summary>The samples captured so far.</summary>
    public int Count { get; private set; }

    /// <summary>The clip's length.</summary>
    public TimeSpan Length => TimeSpan.FromSeconds((double)Count / SampleRate);

    /// <summary>The clip captured, for the speech-to-text; valid until <see cref="Clear"/>.</summary>
    public ReadOnlyMemory<float> Clip => _samples.AsMemory(0, Count);

    /// <summary>Adds samples, converted to floats between -1 and 1; those past the 15 seconds are dropped.</summary>
    public void Append(ReadOnlySpan<short> samples)
    {
        var room = Math.Min(samples.Length, Capacity - Count);
        for (var i = 0; i < room; i++)
        {
            _samples[Count + i] = samples[i] / 32768f;
        }

        Count += room;
    }

    /// <summary>Zeroes the samples, so that the voice is held no longer than its exchange (DATA-18).</summary>
    public void Clear()
    {
        Array.Clear(_samples, 0, Count);
        Count = 0;
    }
}
