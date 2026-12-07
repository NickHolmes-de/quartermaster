using Quartermaster.Pipe;

namespace Quartermaster.Ui.Link;

/// <summary>
/// The UI's connection to the background app (docs/app.md "The UI Executable"): it makes the handshake, holds the
/// connection while the app answers, and tries again while none is running, so that the window connects once the app
/// starts. A refusal ends it, since a build that differs stays different. Each change of state is raised once, on the
/// loop's thread, through <see cref="Changed"/>.
/// </summary>
/// <param name="connect">Opens the pipe and makes the handshake, as <see cref="PipeClient.ConnectAsync"/> does.</param>
/// <param name="retry">How long to wait before trying again; <see cref="RetryWait"/> unless a test gives another.</param>
internal sealed class BackgroundLink(Func<CancellationToken, Task<PipeHandshake>> connect, TimeSpan? retry = null)
{
    /// <summary>How long the link waits before it tries to reach the app again.</summary>
    public static readonly TimeSpan RetryWait = TimeSpan.FromSeconds(2);

    private readonly TimeSpan _retry = retry ?? RetryWait;

    /// <summary>Raised on the loop's thread at each change of state.</summary>
    public event Action<LinkState>? Changed;

    /// <summary>The state last raised.</summary>
    public LinkState State { get; private set; } = new Reaching();

    /// <summary>The link to the background app of this Windows session.</summary>
    public static BackgroundLink ForThisSession()
    {
        var name = PipeServer.NameForThisSession();
        return new BackgroundLink(token => PipeClient.ConnectAsync(name, token));
    }

    /// <summary>
    /// Reaches the app and holds the connection until <paramref name="cancellationToken"/> is cancelled or the app
    /// refuses the window.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                try
                {
                    switch (await connect(cancellationToken))
                    {
                        case HandshakeOpened { Stream: var stream }:
                            await using (stream)
                            {
                                Set(new Connected());
                                if (await HoldAsync(stream, cancellationToken) is { } reason)
                                {
                                    Set(new TurnedAway(reason));
                                    return;
                                }
                            }

                            Set(new NotRunning());
                            break;
                        case HandshakeRefused { Reason: var reason }:
                            Set(new TurnedAway(reason));
                            return;
                        case HandshakeUnreached:
                            Set(new NotRunning());
                            break;
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    // A failure the pipe's own handling did not foresee ends this connection like the app going, so
                    // that the window never shows a connection that is gone, and the link tries again.
                    Set(new NotRunning());
                }

                await Task.Delay(_retry, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The window closed.
        }
    }

    /// <summary>
    /// Reads what the app sends until it goes; the reason when it refused the window or broke the protocol, and null
    /// when it closed the pipe.
    /// </summary>
    private static async Task<string?> HoldAsync(Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            while (await PipeFraming.ReadAsync(stream, cancellationToken) is { } message)
            {
                if (message is Refused { Reason: var reason })
                {
                    return reason;
                }

                // No other case is sent to the UI yet: the tasks that add the settings' state handle theirs.
            }
        }
        catch (PipeProtocolException e)
        {
            return e.Message;
        }
        catch (Exception e) when (e is IOException or EndOfStreamException or ObjectDisposedException)
        {
            // The app is gone.
        }

        return null;
    }

    private void Set(LinkState state)
    {
        // Two states are the same when the window shows the same sentence for them.
        if (state.Text == State.Text)
        {
            return;
        }

        State = state;
        Changed?.Invoke(state);
    }
}
