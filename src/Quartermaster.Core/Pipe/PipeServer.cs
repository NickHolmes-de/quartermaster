using System.Diagnostics;
using System.IO.Pipes;
using Quartermaster.Logging;

namespace Quartermaster.Pipe;

/// <summary>
/// The background app's end of the pipe the UI process talks to (ADR 0043, docs/app-pipe.md): one named pipe that only
/// the player's account can open, created as the first instance of its name, serving one client at a time. Each side's
/// first message is a <see cref="Hello"/>, and a version that differs, a first message that is no hello, or a message
/// that breaks the protocol closes the connection with a <see cref="Refused"/>. What a client sends after the hello is
/// handed to <see cref="Received"/> through <c>post</c>, one at a time, so that state stays on the dispatcher. Nothing
/// from a message is logged but a refused client's protocol version, a number.
/// </summary>
/// <param name="name">The pipe's name; <see cref="NameForThisSession"/> unless a test gives another.</param>
/// <param name="post">Posts an item to the dispatcher; every event is raised in such an item.</param>
/// <param name="helloWait">How long a client may take to send its hello, so that one that sends nothing can't hold the
/// one connection; <see cref="HelloWait"/> unless a test gives another.</param>
public sealed class PipeServer(string name, Action<Action> post, AppLog log, TimeSpan? helloWait = null) : IDisposable
{
    /// <summary>How long a client may take to send its hello.</summary>
    public static readonly TimeSpan HelloWait = TimeSpan.FromSeconds(5);

    /// <summary>How long a client refused is given to read the reason and close, before the server closes its end.</summary>
    private static readonly TimeSpan RefusedWait = TimeSpan.FromSeconds(1);

    private readonly TimeSpan _helloWait = helloWait ?? HelloWait;
    private readonly CancellationTokenSource _stop = new();

    // Keeps Start's creation of the pipe apart from Stop's close, which run on different threads, so that a Stop that
    // comes first leaves no pipe made after it.
    private readonly Lock _gate = new();
    private NamedPipeServerStream? _stream;

    /// <summary>Raised on the dispatcher once a client's hello was answered.</summary>
    public event Action? Connected;

    /// <summary>Raised on the dispatcher once a client that had connected is gone.</summary>
    public event Action? Disconnected;

    /// <summary>Raised on the dispatcher with each message a connected client sends after its hello.</summary>
    public event Action<PipeMessage>? Received;

    /// <summary>Completes once the server's loop has ended, after <see cref="Stop"/>.</summary>
    public Task Running { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// The pipe's name in the player's Windows session, so that the players of two sessions on one PC each reach their
    /// own app.
    /// </summary>
    public static string NameForThisSession()
    {
        using var process = Process.GetCurrentProcess();
        return $"Quartermaster.{process.SessionId}.BackgroundApp";
    }

    /// <summary>
    /// Creates the pipe and starts serving it on the thread pool.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A pipe of the name already exists, whoever made it, since the pipe
    /// is created as the first instance of its name, so that another process can't stand in for the app.</exception>
    /// <exception cref="IOException">A pipe of the name already exists with all its instances in use.</exception>
    public void Start()
    {
        lock (_gate)
        {
            // A shutdown that stopped the server before it started leaves it stopped.
            if (_stop.IsCancellationRequested)
            {
                return;
            }

            // CurrentUserOnly gives the pipe an access list that admits only this process's account, and
            // FirstPipeInstance fails if any process made a pipe of the name first. One instance: one client at a time.
            var stream = new NamedPipeServerStream(
                name,
                PipeDirection.InOut,
                maxNumberOfServerInstances: 1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);
            _stream = stream;
            Running = Task.Run(() => ServeAsync(stream, _stop.Token));
        }
    }

    /// <summary>
    /// Closes the pipe, ending a connection and the loop; called in the shutdown's first step. A client is no longer
    /// served, and no event is raised after the items already posted.
    /// </summary>
    public void Stop()
    {
        lock (_gate)
        {
            _stop.Cancel();
            _stream?.Dispose();
        }
    }

    public void Dispose()
    {
        Stop();
        _stop.Dispose();
    }

    private async Task ServeAsync(NamedPipeServerStream stream, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await stream.WaitForConnectionAsync(token);
                await ConnectionAsync(stream, token);
                Disconnect(stream);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (InvalidOperationException)
            {
                // Disconnect found the client never connected, or already gone.
            }
            catch (Exception e)
            {
                // Logged where it happens, so that the pipe never ends unseen; the app goes on without it.
                log.Error("The pipe stopped taking connections", e);
                return;
            }
        }
    }

    /// <summary>
    /// Ends the client's connection, so that the one instance can take the next. One that fails on a pipe already
    /// broken is logged, and the next wait for a client says whether the pipe still serves.
    /// </summary>
    private void Disconnect(NamedPipeServerStream stream)
    {
        try
        {
            stream.Disconnect();
        }
        catch (IOException e)
        {
            log.Warning($"The pipe's last client did not disconnect cleanly: {AppLog.Describe(e)}");
        }
    }

    private async Task ConnectionAsync(NamedPipeServerStream stream, CancellationToken token)
    {
        var connected = false;
        try
        {
            if (!await HelloAsync(stream, token))
            {
                return;
            }

            connected = true;
            log.Info("The UI connected");
            post(() => Connected?.Invoke());

            // The next message is read only once the dispatcher has handled this one, so that a client that sends faster
            // than the app handles waits on its own write, and can't make the dispatcher's queue grow without limit.
            // An item the shutdown drops never completes; Stop's cancellation ends the wait.
            while (await PipeFraming.ReadAsync(stream, token) is { } message)
            {
                var handled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                post(() =>
                {
                    try
                    {
                        Received?.Invoke(message);
                    }
                    finally
                    {
                        handled.SetResult();
                    }
                });
                await handled.Task.WaitAsync(token);
            }
        }
        catch (PipeProtocolException e)
        {
            // The reason is the protocol's own sentence, never a value from the message.
            log.Warning($"The pipe refused a message: {e.Message}");
            await RefuseAsync(stream, e.Message, token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            log.Warning("The pipe refused a client that sent no hello in time");
            await RefuseAsync(stream, "No hello came in time", token);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The client is gone, or the pipe was closed by Stop.
        }
        finally
        {
            if (connected)
            {
                log.Info("The UI left");
                post(() => Disconnected?.Invoke());
            }
        }
    }

    /// <summary>Takes the client's hello and answers it; false when the connection is to close.</summary>
    private async Task<bool> HelloAsync(NamedPipeServerStream stream, CancellationToken token)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
        wait.CancelAfter(_helloWait);
        switch (await PipeFraming.ReadAsync(stream, wait.Token))
        {
            case null:
                return false;
            case Hello { Version: PipeFraming.Version }:
                await PipeFraming.WriteAsync(stream, new Hello(PipeFraming.Version), token);
                return true;
            case Hello other:
                log.Warning($"The pipe refused a client of protocol {other.Version}, since the app speaks {PipeFraming.Version}");
                await RefuseAsync(stream, $"The background app speaks protocol {PipeFraming.Version}, not {other.Version}", token);
                return false;
            default:
                throw new PipeProtocolException("The first message must be a hello");
        }
    }

    /// <summary>
    /// Sends the reason, then waits briefly for the client to close, so that closing this end does not discard the
    /// reason before the client has read it.
    /// </summary>
    private static async Task RefuseAsync(NamedPipeServerStream stream, string reason, CancellationToken token)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
        wait.CancelAfter(RefusedWait);
        try
        {
            await PipeFraming.WriteAsync(stream, new Refused(reason), wait.Token);
            var buffer = new byte[256];
            while (await stream.ReadAsync(buffer, wait.Token) > 0)
            {
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The client did not close in time, or is gone already.
        }
    }
}
