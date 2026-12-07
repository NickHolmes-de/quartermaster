namespace Quartermaster.Voice.Speaking;

/// <summary>
/// The acknowledgement tone: a short sine, made by the code, so that it needs no file (docs/voice-speaking.md "The
/// Clips").
/// </summary>
public static class Tone
{
    /// <summary>The tone at the clips' rate, made once, since every acknowledgement plays the same samples.</summary>
    public static ReadOnlyMemory<float> AtClipRate { get; } = Samples(ClipFiles.SampleRate);

    /// <summary>The tone's samples at <paramref name="sampleRate"/>: 120 ms at 880 Hz, faded in and out over 10 ms.</summary>
    public static float[] Samples(int sampleRate)
    {
        var count = sampleRate * 120 / 1000;
        var fade = sampleRate / 100;
        var samples = new float[count];
        for (var i = 0; i < count; i++)
        {
            var envelope = Math.Min(1.0, Math.Min(i, count - 1 - i) / (double)fade);
            samples[i] = (float)(0.25 * envelope * Math.Sin(2 * Math.PI * 880 * i / sampleRate));
        }

        return samples;
    }
}
