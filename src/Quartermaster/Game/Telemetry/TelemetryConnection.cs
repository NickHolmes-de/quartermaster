using System.Globalization;
using Quartermaster.Game.Telemetry.Grpc;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.Logging;

namespace Quartermaster.Game.Telemetry;

/// <summary>
/// The connection to the game's telemetry stream, for one game run (docs/telemetry.md "The Connection").
/// <see cref="Start"/> at the game's start loads the build's schema and calls <c>TelemetryStream</c> on
/// each port in turn; while no port answers, or after the stream ends, it tries again every
/// <see cref="RetryDelay"/>, and after a stream that ended at a fault, after a wait that grows with each fault in a row
/// (<see cref="FaultDelay"/>). <see cref="Stop"/> at the game's stop ends it. Start and Stop run on the
/// dispatcher; the connection itself runs off it, and hands each frame to its callback there, so that it
/// holds no state on the dispatcher.
/// </summary>
internal sealed class TelemetryConnection : IDisposable
{
    /// <summary>
    /// Takes one frame, with the schema of its build. The frame is a span of the stream's reused buffer, valid only
    /// during the call, so that a frame costs no allocation; a span can't be kept past it.
    /// </summary>
    public delegate void FrameHandler(ProtoSchema schema, ReadOnlySpan<byte> frame);

    /// <summary>The wait before the next try, after no port answered or the stream ended.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    /// <summary>The longest wait after faulty streams in a row (<see cref="FaultDelay"/>).</summary>
    public static readonly TimeSpan MaxFaultDelay = TimeSpan.FromMinutes(2);

    private readonly Func<GameInstall, CancellationToken, Task<ProtoSchema>> _schema;
    private readonly Func<GameInstall, IReadOnlyList<int>> _ports;
    private readonly Func<int, GrpcClient> _client;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly FrameHandler _frame;
    private readonly AppLog _log;

    private CancellationTokenSource? _run;
    private GameInstall? _install;

    /// <param name="schema">Loads the install's schema, as <see cref="TelemetryDefinitions.LoadAsync"/> does.</param>
    /// <param name="ports">The ports to try, as <see cref="TelemetryPorts.For"/> gives them.</param>
    /// <param name="client">A client for a port, as <see cref="GrpcClient.Loopback"/> makes it.</param>
    /// <param name="delay">Waits, as <see cref="Task.Delay(TimeSpan, CancellationToken)"/> does.</param>
    /// <param name="frame">Takes each frame, with the schema of its build, off the dispatcher.</param>
    public TelemetryConnection(
        Func<GameInstall, CancellationToken, Task<ProtoSchema>> schema,
        Func<GameInstall, IReadOnlyList<int>> ports,
        Func<int, GrpcClient> client,
        Func<TimeSpan, CancellationToken, Task> delay,
        FrameHandler frame,
        AppLog log)
    {
        _schema = schema;
        _ports = ports;
        _client = client;
        _delay = delay;
        _frame = frame;
        _log = log;
    }

    /// <summary>
    /// Raised off the dispatcher, with the build's schema and the port, each time the service answers a call of
    /// the stream.
    /// </summary>
    public event Action<ProtoSchema, int>? Answered;

    /// <summary>
    /// Raised off the dispatcher after a call of the stream that the service answered has ended, however it
    /// ended, a stop included, after its last frame.
    /// </summary>
    public event Action? StreamEnded;

    /// <summary>The current run, or the last one; it completes once the run has stopped.</summary>
    public Task Running => _running;

    private Task<RunEnd> _running = Task.FromResult(RunEnd.Stopped);

    /// <summary>
    /// Starts a run for the install, unless one runs for it already or ended because the build has no stream. A run
    /// for the same install that ended at a failure is started again, and a run for another install is stopped first.
    /// </summary>
    public void Start(GameInstall install)
    {
        if (_run is not null && _install == install && !(_running.IsCompleted && _running.Result == RunEnd.Failed))
        {
            return;
        }

        Stop();
        var run = new CancellationTokenSource();
        _run = run;
        _install = install;
        // The token is taken here, since Stop may dispose the source before the run begins.
        var token = run.Token;
        _running = Task.Run(() => RunAsync(install, token), CancellationToken.None);
    }

    /// <summary>Stops the run, if one runs; <see cref="Running"/> completes once it has.</summary>
    public void Stop()
    {
        if (_run is not { } run)
        {
            return;
        }

        _run = null;
        _install = null;
        run.Cancel();
        run.Dispose();
    }

    public void Dispose() => Stop();

    private async Task<RunEnd> RunAsync(GameInstall install, CancellationToken cancellationToken)
    {
        try
        {
            var schema = await _schema(install, cancellationToken);
            if (!TelemetryClient.HasStream(schema))
            {
                _log.Info($"The game ({install.Channel}) has no telemetry stream in its definitions, so telemetry is not used");
                return RunEnd.NoStream;
            }

            var ports = _ports(install);
            var waiting = false;
            var faults = 0;
            while (true)
            {
                var end = StreamEnd.NoAnswer;
                foreach (var port in ports)
                {
                    end = await StreamAsync(schema, port, cancellationToken);
                    if (end != StreamEnd.NoAnswer)
                    {
                        break;
                    }
                }

                if (end != StreamEnd.NoAnswer)
                {
                    waiting = false;
                }
                else if (!waiting)
                {
                    waiting = true;
                    var list = string.Join(", ", ports.Select(port => port.ToString(CultureInfo.InvariantCulture)));
                    _log.Info($"The telemetry service does not answer on port {list}, so it is tried again every {RetryDelay.TotalSeconds:0} s");
                }

                faults = end switch
                {
                    StreamEnd.Faulted => faults + 1,
                    StreamEnd.Ended => 0,
                    _ => faults,
                };
                var wait = end == StreamEnd.Faulted ? FaultDelay(faults) : RetryDelay;
                if (end == StreamEnd.Faulted)
                {
                    _log.Info($"The telemetry stream is tried again in {wait.TotalSeconds:0} s, after {faults} faulty streams in a row");
                }

                await _delay(wait, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _log.Debug("The telemetry connection stopped");
            return RunEnd.Stopped;
        }
        catch (Exception e)
        {
            _log.Error("The telemetry connection failed", e);
            return RunEnd.Failed;
        }
    }

    /// <summary>
    /// The wait after <paramref name="faults"/> faulty streams in a row: <see cref="RetryDelay"/> doubled for each, up
    /// to <see cref="MaxFaultDelay"/>, so that a service that keeps sending what can't be read is not called again and
    /// again (GAME-7).
    /// </summary>
    internal static TimeSpan FaultDelay(int faults)
    {
        var wait = RetryDelay;
        for (var i = 0; i < faults && wait < MaxFaultDelay; i++)
        {
            wait *= 2;
        }

        return wait < MaxFaultDelay ? wait : MaxFaultDelay;
    }

    /// <summary>
    /// One call of the stream on one port, until it ends: whether the service answered on that port, so that the
    /// other ports are not tried, and whether the stream ended at a fault. A fault ends only this stream, never the
    /// run (GAME-7).
    /// </summary>
    private async Task<StreamEnd> StreamAsync(ProtoSchema schema, int port, CancellationToken cancellationToken)
    {
        using var grpc = _client(port);
        var client = new TelemetryClient(grpc, schema);
        var answered = false;
        long frames = 0;
        try
        {
            await foreach (var frame in client.StreamAsync(
                () =>
                {
                    answered = true;
                    _log.Info($"The telemetry service answers on port {port}");
                    Answered?.Invoke(schema, port);
                },
                cancellationToken))
            {
                if (frames++ == 0)
                {
                    _log.Info("The telemetry stream sends frames");
                }

                _frame(schema, frame.Span);
            }

            _log.Info($"The telemetry stream ended after {frames} frames");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // A connection that timed out: nothing listens there.
            _log.Debug($"The telemetry service does not answer on port {port} in time");
        }
        catch (HttpRequestException e) when (!answered)
        {
            _log.Debug($"The telemetry service does not answer on port {port}: {AppLog.Describe(e)}");
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            // The connection broke, as it does when the game quits before the app reports its stop.
            _log.Info($"The telemetry stream on port {port} broke off after {frames} frames: {AppLog.Describe(e)}");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // A refused or unreadable message, a status other than OK, or a fault in the code that took a frame. A
            // cancellation that reaches here is the run's stop, since the first catch took the others, so that it goes on
            // to end the run.
            _log.Warning($"The telemetry stream on port {port} ended after {frames} frames: {AppLog.Describe(e)}");
            return StreamEnd.Faulted;
        }
        finally
        {
            if (answered)
            {
                RaiseStreamEnded();
            }
        }

        return answered ? StreamEnd.Ended : StreamEnd.NoAnswer;
    }

    /// <summary>
    /// Raises <see cref="StreamEnded"/>; a subscriber that throws is logged by the exception's type (DATA-6), and the
    /// run goes on, as the game-state layer's subscriptions do, so that one part's fault does not end the stream.
    /// </summary>
    private void RaiseStreamEnded()
    {
        try
        {
            StreamEnded?.Invoke();
        }
        catch (Exception e)
        {
            _log.Error("A subscriber to the end of the telemetry stream failed", e);
        }
    }

    /// <summary>How a run ended, so that <see cref="Start"/> starts again only a run that failed.</summary>
    private enum RunEnd
    {
        /// <summary>It was stopped, or none ran.</summary>
        Stopped,

        /// <summary>The build's definitions have no stream, which holds for as long as the build is installed.</summary>
        NoStream,

        /// <summary>It ended at a failure outside a stream, such as loading the definitions.</summary>
        Failed,
    }

    private enum StreamEnd
    {
        /// <summary>No service answered on the port.</summary>
        NoAnswer,

        /// <summary>The stream ended or broke off, as when the game quits.</summary>
        Ended,

        /// <summary>The stream ended at a refused or unreadable message, or another fault.</summary>
        Faulted,
    }
}
