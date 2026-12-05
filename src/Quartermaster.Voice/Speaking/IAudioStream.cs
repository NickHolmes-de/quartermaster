namespace Quartermaster.Voice.Speaking;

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
