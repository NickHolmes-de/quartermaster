using System.IO.Pipes;
using System.Threading.Channels;
using Mags.Logging;
using Mags.Protocol;

namespace Mags.Pipe;

/// <summary>
/// The background app's end of the pipe the UI process talks to (ADR 0043, docs/app-pipe.md): one named pipe,
/// <c>Mags.BackgroundApp</c> (<see cref="Contract.PipeName"/>, ADR 0048), that only the player's account can open,
/// created as the first instance of its name, serving one client at a time. Each side's first message is a hello, and
/// a version that differs, a first message that is no hello, or a message that breaks the protocol closes the
/// connection with an <see cref="AppMessage.Refused"/> of its reason. What a client sends after the hello is handed to
/// <see cref="Received"/> through <c>post</c>, one at a time, so that state stays on the dispatcher, and what the
/// dispatcher sends goes out through <see cref="Send"/>, written by the connection's own writer. Nothing from a message
/// is logged but a refused client's protocol version, a number.
/// </summary>
/// <param name="name">The pipe's name; <see cref="Contract.PipeName"/> unless a test gives another.</param>
/// <param name="post">Posts an item to the dispatcher; every event is raised in such an item.</param>
/// <param name="helloWait">How long a client may take to send its hello, so that one that sends nothing can't hold the
/// one connection; <see cref="HelloWait"/> unless a test gives another.</param>
public sealed class PipeServer(string name, Action<Action> post, AppLog log, TimeSpan? helloWait = null) : IDisposable
{
    /// <summary>How long a client may take to send its hello.</summary>
    public static readonly TimeSpan HelloWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The most messages waiting to be written to a client; one that reads none of them while more are sent is
    /// dropped, so that the outbox can't grow without limit.
    /// </summary>
    public const int OutboxLength = 16;

    /// <summary>How long a client refused is given to read the reason and close, before the server closes its end.</summary>
    private static readonly TimeSpan RefusedWait = TimeSpan.FromSeconds(1);

    private readonly TimeSpan _helloWait = helloWait ?? HelloWait;
    private readonly CancellationTokenSource _stop = new();

    // Keeps Start's creation of the pipe apart from Stop's close, which run on different threads, so that a Stop that
    // comes first leaves no pipe made after it.
    private readonly Lock _gate = new();
    private NamedPipeServerStream? _stream;

    // The connected client's outbox: set on the loop's thread before Connected is posted and cleared as the client
    // goes, read by Send on the dispatcher.
    private volatile Outbox? _outbox;

    /// <summary>Raised on the dispatcher once a client's hello was answered.</summary>
    public event Action? Connected;

    /// <summary>Raised on the dispatcher once a client that had connected is gone.</summary>
    public event Action? Disconnected;

    /// <summary>Raised on the dispatcher with each message a connected client sends after its hello.</summary>
    public event Action<UiMessage>? Received;

    /// <summary>Completes once the server's loop has ended, after <see cref="Stop"/>.</summary>
    public Task Running { get; private set; } = Task.CompletedTask;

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

    /// <summary>
    /// Sends <paramref name="message"/> to the connected client, if there is one, without waiting for the write, so that
    /// the dispatcher never waits on the pipe. Messages are written in the order sent. A client whose outbox is full,
    /// since it reads nothing, is dropped and logged.
    /// </summary>
    public void Send(AppMessage message)
    {
        if (_outbox is not { } outbox || outbox.Messages.Writer.TryWrite(message))
        {
            return;
        }

        // A full outbox, or one completed as its client goes, in which case the drop changes nothing.
        if (outbox.Drop())
        {
            log.Warning("The pipe dropped its client, since it read nothing of what was sent");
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
        try
        {
            if (!await HelloAsync(stream, token))
            {
                return;
            }
        }
        catch (PipeProtocolException e)
        {
            await RefuseAsync(stream, e, token);
            return;
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The client is gone, or the pipe was closed by Stop.
            return;
        }

        // The outbox's own writer is the only one writing to the stream from here, until it has ended.
        using var outbox = new Outbox(token);
        var writing = WriteAsync(stream, outbox);
        _outbox = outbox;
        log.Info("The UI connected");
        post(() => Connected?.Invoke());
        PipeProtocolException? broken = null;
        try
        {
            // The next message is read only once the dispatcher has handled this one, so that a client that sends faster
            // than the app handles waits on its own write, and can't make the dispatcher's queue grow without limit.
            // An item the shutdown drops never completes; Stop's cancellation, or the client's drop, ends the wait.
            while (await PipeFraming.ReadUiMessageAsync(stream, outbox.End) is { } message)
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
                await handled.Task.WaitAsync(outbox.End);
            }
        }
        catch (PipeProtocolException e)
        {
            broken = e;
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The client is gone or was dropped, or the pipe was closed by Stop.
        }
        finally
        {
            // Closed first, so that a send from here on is not taken for a client that reads nothing, and so that the
            // writer ends however the loop did.
            outbox.Close();
            _outbox = null;
            log.Info("The UI left");
            post(() => Disconnected?.Invoke());
        }

        // What was sent before is written first, so that the refusal's frame is never written into another's.
        var written = true;
        try
        {
            await writing.WaitAsync(RefusedWait, token);
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
            // The client reads nothing, or the pipe was closed by Stop: the write is cancelled, and no refusal can be
            // written cleanly.
            written = false;
            outbox.Cancel();
            await writing;
        }

        if (written && broken is not null)
        {
            await RefuseAsync(stream, broken, token);
        }
    }

    /// <summary>
    /// Writes what the dispatcher sends, in order, until the outbox is closed or the connection ends. A message over the
    /// bound is logged and skipped, since nothing of it was written.
    /// </summary>
    private async Task WriteAsync(NamedPipeServerStream stream, Outbox outbox)
    {
        try
        {
            await foreach (var message in outbox.Messages.Reader.ReadAllAsync(outbox.End))
            {
                try
                {
                    await PipeFraming.WriteAsync(stream, message, outbox.End);
                }
                catch (PipeProtocolException e)
                {
                    log.Warning($"The pipe did not send a message: {e.Message}");
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The client is gone or was dropped, or the pipe was closed by Stop.
        }
    }

    /// <summary>Takes the client's hello and answers it; false when the connection is to close.</summary>
    private async Task<bool> HelloAsync(NamedPipeServerStream stream, CancellationToken token)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
        wait.CancelAfter(_helloWait);
        UiMessage? first;
        try
        {
            first = await PipeFraming.ReadUiMessageAsync(stream, wait.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            log.Warning("The pipe refused a client that sent no hello in time");
            await RefuseAsync(stream, RefusalReason.NoHelloInTime, token);
            return false;
        }

        if (first is null)
        {
            return false;
        }

        var version = first switch
        {
            UiMessage.Hello { Version: var spoken } => spoken,
            UiMessage.SetCallouts => throw new PipeProtocolException(RefusalReason.FirstMessageNotHello, "The first message must be a hello"),
        };
        if (version != ProtocolVersion.Current)
        {
            log.Warning($"The pipe refused a client of protocol {version}, since the app speaks {ProtocolVersion.Current}");
            await RefuseAsync(stream, RefusalReason.VersionDiffers, token);
            return false;
        }

        await PipeFraming.WriteAsync(stream, new AppMessage.Hello(ProtocolVersion.Current), token);
        return true;
    }

    /// <summary>Refuses a message that broke the protocol, with its reason.</summary>
    private async Task RefuseAsync(NamedPipeServerStream stream, PipeProtocolException broken, CancellationToken token)
    {
        // The exception's message is the protocol's own sentence, never a value from the message.
        log.Warning($"The pipe refused a message: {broken.Message}");
        await RefuseAsync(stream, broken.Reason, token);
    }

    /// <summary>
    /// Sends the reason, with the app's version, then waits briefly for the client to close, so that closing this end
    /// does not discard the reason before the client has read it.
    /// </summary>
    private static async Task RefuseAsync(NamedPipeServerStream stream, RefusalReason reason, CancellationToken token)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
        wait.CancelAfter(RefusedWait);
        try
        {
            await PipeFraming.WriteAsync(stream, new AppMessage.Refused(reason, ProtocolVersion.Current), wait.Token);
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

    /// <summary>
    /// A connected client's messages waiting to be written, and the token that ends its connection: cancelled by
    /// <see cref="Stop"/>, by a drop, or by a write that does not end once the client has gone.
    /// </summary>
    private sealed class Outbox : IDisposable
    {
        private readonly CancellationTokenSource _end;
        private readonly Lock _gate = new();
        private bool _closed;

        public Outbox(CancellationToken stop)
        {
            _end = CancellationTokenSource.CreateLinkedTokenSource(stop);
            End = _end.Token;
        }

        public Channel<AppMessage> Messages { get; } = Channel.CreateBounded<AppMessage>(
            new BoundedChannelOptions(OutboxLength) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });

        /// <summary>The token that ends the connection, read after the outbox is disposed too.</summary>
        public CancellationToken End { get; }

        /// <summary>Ends the connection of a client that reads nothing; false when it had already ended.</summary>
        public bool Drop()
        {
            lock (_gate)
            {
                if (_closed)
                {
                    return false;
                }

                _closed = true;
                _end.Cancel();
                return true;
            }
        }

        /// <summary>Takes no more messages; those taken are still written.</summary>
        public void Close()
        {
            lock (_gate)
            {
                _closed = true;
                Messages.Writer.TryComplete();
            }
        }

        /// <summary>Cancels the write under way, once the outbox is closed.</summary>
        public void Cancel()
        {
            lock (_gate)
            {
                _end.Cancel();
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _end.Dispose();
            }
        }
    }
}
