using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Microsoft.Win32.SafeHandles;
using Mags.Logging;
using Mags.Protocol;

namespace Mags.Pipe;

/// <summary>
/// The background app's end of the pipe the UI process talks to (ADR 0043, docs/app-pipe.md): one named pipe,
/// <c>Mags.BackgroundApp</c> (<see cref="Contract.PipeName"/>), that only the player's account can open,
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
public sealed partial class PipeServer(string name, Action<Action> post, AppLog log, TimeSpan? helloWait = null) : IDisposable
{
    /// <summary>How long a client may take to send its hello.</summary>
    public static readonly TimeSpan HelloWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The most messages waiting to be written to a client; one that reads none of them while more are sent is
    /// dropped, so that the outbox can't grow without limit.
    /// </summary>
    public const int OutboxLength = 32;

    /// <summary>How long a client that goes is given to read what its outbox holds, before a refusal or the close.</summary>
    private static readonly TimeSpan OutboxWait = TimeSpan.FromSeconds(1);

    // ERROR_NO_DATA as an HRESULT: "The pipe is being closed."
    private const int ErrorNoData = unchecked((int)0x800700E8);

    private readonly TimeSpan _helloWait = helloWait ?? HelloWait;
    private readonly CancellationTokenSource _stop = new();

    // Keeps Start's creation of the pipe apart from Stop's close, which run on different threads, so that a Stop that
    // comes first leaves no pipe made after it.
    private readonly Lock _gate = new();
    private NamedPipeServerStream? _stream;

    // The connected client's outbox: set on the loop's thread before Connected is posted and cleared as the client
    // goes, read by Send on the dispatcher.
    private volatile Outbox? _outbox;

    // The connected client's process ID, set and cleared with the outbox; 0 while none is connected or Windows gave none.
    private volatile int _clientProcess;

    /// <summary>Raised on the dispatcher once a client's hello was answered.</summary>
    public event Action? Connected;

    /// <summary>Raised on the dispatcher once a client that had connected is gone.</summary>
    public event Action? Disconnected;

    /// <summary>Raised on the dispatcher with each message a connected client sends after its hello.</summary>
    public event Action<UiMessage>? Received;

    /// <summary>
    /// The connected client's process ID, as Windows gives it for the pipe, so that the app can tell whether the
    /// client's window is in front (DATA-26); null while no client is connected, or when Windows gave none. Read on the
    /// dispatcher, where it holds from <see cref="Connected"/> to <see cref="Disconnected"/>.
    /// </summary>
    public int? ClientProcess => _clientProcess is var id and not 0 ? id : null;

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

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DisconnectNamedPipe(SafePipeHandle pipe);

    /// <summary>
    /// Waits for a client to connect; false when one connected and closed before the wait began, after freeing the
    /// instance for the next. Windows keeps such a client on the instance, failing every wait with
    /// <c>ERROR_NO_DATA</c> until it is disconnected, and <see cref="NamedPipeServerStream.Disconnect"/> refuses a
    /// pipe it never saw connect. So Windows' own call frees it, which keeps the one instance and with it the pipe's name.
    /// </summary>
    /// <exception cref="Win32Exception">The instance could not be freed.</exception>
    internal static async Task<bool> WaitForClientAsync(NamedPipeServerStream stream, CancellationToken token)
    {
        try
        {
            await stream.WaitForConnectionAsync(token);
            return true;
        }
        catch (IOException e) when (e.HResult == ErrorNoData)
        {
            if (!DisconnectNamedPipe(stream.SafePipeHandle))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            return false;
        }
    }

    private async Task ServeAsync(NamedPipeServerStream stream, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                if (!await WaitForClientAsync(stream, token))
                {
                    continue;
                }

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
        // Disposed once its writer has ended: every path below waits for it.
        using var end = new AppEnd(stream);
        ClientHandshake handshake;
        try
        {
            handshake = await end.AnswerHelloAsync(_helloWait, token);
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
        {
            // The pipe was closed by Stop.
            return;
        }

        var opened = handshake switch
        {
            ClientOpened => true,
            ClientRefused refused => Refused(refused),
            ClientGone => false,
        };
        if (!opened)
        {
            return;
        }

        // The outbox's own writer is the only one writing to the stream from here, until it has ended.
        using var outbox = new Outbox(token);
        var writing = WriteAsync(end, outbox);
        _outbox = outbox;
        _clientProcess = GetNamedPipeClientProcessId(stream.SafePipeHandle, out var process) ? (int)process : 0;
        log.Info("The UI connected");
        post(() => Connected?.Invoke());
        PipeProtocolException? broken = null;
        try
        {
            // The next message is read only once the dispatcher has handled this one, so that a client that sends faster
            // than the app handles waits on its own write, and can't make the dispatcher's queue grow without limit.
            // An item the shutdown drops never completes; Stop's cancellation, or the client's drop, ends the wait.
            while (await end.ReadAsync(outbox.End) is { } message)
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
            _clientProcess = 0;
            log.Info("The UI left");
            post(() => Disconnected?.Invoke());
        }

        // What was sent before is written first, so that the refusal's frame is never written into another's.
        var written = true;
        try
        {
            await writing.WaitAsync(OutboxWait, token);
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
            log.Warning($"The pipe refused a message: {broken.Reason.Sentence}");
            await end.RefuseAsync(broken.Reason, token);
        }
    }

    /// <summary>
    /// Writes what the dispatcher sends, in order, until the outbox is closed or the connection ends. A message over the
    /// bound is logged and skipped, since nothing of it was written.
    /// </summary>
    private async Task WriteAsync(AppEnd end, Outbox outbox)
    {
        try
        {
            await foreach (var message in outbox.Messages.Reader.ReadAllAsync(outbox.End))
            {
                try
                {
                    await end.WriteAsync(message, outbox.End);
                }
                catch (PipeProtocolException e)
                {
                    log.Warning($"The pipe did not send a message: {e.Reason.Sentence}");
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The client is gone or was dropped, or the pipe was closed by Stop.
        }
    }

    /// <summary>Logs a client the handshake refused, with no value from its messages but its version; false.</summary>
    private bool Refused(ClientRefused refused)
    {
        log.Warning(refused switch
        {
            { Reason: RefusalReason.NoHelloInTime } => "The pipe refused a client that sent no hello in time",
            { Reason: RefusalReason.VersionDiffers, ClientVersion: var version } =>
                $"The pipe refused a client of protocol {version}, since the app speaks {Contract.ProtocolVersion}",
            { Reason: var reason } => $"The pipe refused a message: {reason.Sentence}",
        });
        return false;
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
