namespace Mags.Protocol;

/// <summary>
/// The UI's end of a connection to the background app (ADR 0049, docs/app-pipe.md "The Messages"): it reads what the
/// app sends and writes what the UI sends, so that a message sent the wrong way doesn't compile. It owns the
/// connection's stream, which disposing it closes, and keeps two writes from ever interleaving.
/// </summary>
public sealed class UiEnd : IAsyncDisposable
{
    private readonly Stream _stream;

    // One write at a time, so that two frames never interleave: the window sends from the UI thread while the link
    // reads on its own. Never disposed, so that a send waiting on it as the connection closes is let through, and fails
    // on the closed stream, rather than waiting for ever; it holds no handle until its wait handle is asked for.
    private readonly SemaphoreSlim _writing = new(1, 1);

    // Internal, since only the client's half opens a connection to the app.
    internal UiEnd(Stream stream) => _stream = stream;

    /// <summary>Reads the next message the app sent; null when it closed the pipe before a new message began.</summary>
    /// <exception cref="PipeProtocolException">The message breaks the protocol.</exception>
    /// <exception cref="IOException">The pipe failed or closed within a message.</exception>
    public Task<AppMessage?> ReadAsync(CancellationToken cancellationToken) =>
        PipeFraming.ReadAppMessageAsync(_stream, cancellationToken);

    /// <summary>Writes <paramref name="message"/> as one frame, after any write already under way.</summary>
    /// <exception cref="PipeProtocolException">The message is over the bound, so that it is never sent.</exception>
    /// <exception cref="IOException">The pipe failed.</exception>
    public async Task WriteAsync(UiMessage message, CancellationToken cancellationToken)
    {
        await _writing.WaitAsync(cancellationToken);
        try
        {
            await PipeFraming.WriteAsync(_stream, message, cancellationToken);
        }
        finally
        {
            _writing.Release();
        }
    }

    /// <summary>Closes the connection; a write under way or after it fails, as on a pipe that closed.</summary>
    public ValueTask DisposeAsync() => _stream.DisposeAsync();
}
