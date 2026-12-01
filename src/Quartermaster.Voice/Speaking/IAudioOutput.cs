namespace Quartermaster.Voice.Speaking;

/// <summary>
/// Windows' default playback device, through WASAPI in shared mode (docs/voice.md "The Clips"), so that a test stands
/// in for it. What plays goes only to the player, never to the chat (#151).
/// </summary>
public interface IAudioOutput
{
    /// <summary>Opens a stream of mono samples at <paramref name="sampleRate"/>; it plays as samples are written.</summary>
    /// <exception cref="AudioOutputException">The device can't be opened.</exception>
    IAudioStream Open(int sampleRate);
}

/// <summary>One stream of playback. Disposing it stops it at once, played or not.</summary>
public interface IAudioStream : IDisposable
{
    /// <summary>
    /// Queues samples between -1 and 1 to play after those written before. The stream holds a few hundred milliseconds,
    /// so a write of more waits while the rest plays.
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was cancelled while the write waited.</exception>
    void Write(ReadOnlySpan<float> samples, CancellationToken cancellation);

    /// <summary>Waits until every sample written has played.</summary>
    /// <exception cref="OperationCanceledException">The token was cancelled first.</exception>
    void Drain(CancellationToken cancellation);
}

/// <summary>The playback device can't be opened; the error code alone says why.</summary>
internal sealed class AudioOutputException : Exception
{
    public AudioOutputException()
    {
    }

    public AudioOutputException(string message)
        : base(message)
    {
    }

    public AudioOutputException(string message, Exception inner)
        : base(message, inner)
    {
    }

    public AudioOutputException(int error)
        : base(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The playback device failed with 0x{error:X8}")) => HResult = error;
}
