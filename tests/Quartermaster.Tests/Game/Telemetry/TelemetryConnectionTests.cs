using Quartermaster.Game;
using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Grpc;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.Logging;
using Quartermaster.Tests.Game.Telemetry.Grpc;
using static Quartermaster.Tests.Game.Telemetry.Protobuf.Descriptors;

namespace Quartermaster.Tests.Game.Telemetry;

public sealed class TelemetryConnectionTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly GameInstall Live = new(@"C:\Games\StarCitizen\LIVE", "LIVE");

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly List<int> _ports = [];
    private readonly List<byte[]> _frames = [];
    private readonly List<TimeSpan> _delays = [];
    private bool _faultOnFirstFrame;

    public TelemetryConnectionTests()
    {
        _log = new AppLog(TextWriter.Synchronized(_logText), TimeProvider.System, profile: null) { DebugEnabled = true };
    }

    public void Dispose() => _log.Dispose();

    [Fact]
    public async Task Start_TheServiceNotAnsweringYet_TriesEachPortAgainUntilItAnswers()
    {
        var received = new TaskCompletionSource();
        var calls = 0;
        using var connection = Connection(async (port, cancellationToken) =>
        {
            // The first round finds neither port; in the second the default port answers.
            if (Interlocked.Increment(ref calls) <= 3)
            {
                throw new HttpRequestException("No connection could be made");
            }

            if (calls == 4)
            {
                return FakeGrpc.Response(FakeGrpc.Body([1], [2]));
            }

            received.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        });

        connection.Start(Live);
        await received.Task.WaitAsync(Wait, TestContext.Current.CancellationToken);
        connection.Stop();
        await connection.Running.WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.Equal([50051, 2942, 50051, 2942, 50051], _ports);
        Assert.Equal(["1", "2"], _frames.Select(frame => string.Join(" ", frame)));
        Assert.Equal([TelemetryConnection.RetryDelay, TelemetryConnection.RetryDelay], _delays);
        Assert.Contains("does not answer on port 50051, 2942", Log, StringComparison.Ordinal);
        Assert.Contains("answers on port 2942", Log, StringComparison.Ordinal);
        Assert.Contains("ended after 2 frames", Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_TheStreamEnding_ConnectsAgain()
    {
        var reconnected = new TaskCompletionSource();
        var calls = 0;
        using var connection = Connection(async (_, cancellationToken) =>
        {
            switch (Interlocked.Increment(ref calls))
            {
                case 1:
                    return FakeGrpc.Response(FakeGrpc.Body([1]));
                case 2:
                    return FakeGrpc.Response(FakeGrpc.Body([2]), status: 14, message: "shutting down");
                default:
                    reconnected.TrySetResult();
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                    throw new InvalidOperationException();
            }
        });
        var ended = 0;
        connection.StreamEnded += () => Interlocked.Increment(ref ended);

        connection.Start(Live);
        await reconnected.Task.WaitAsync(Wait, TestContext.Current.CancellationToken);
        connection.Stop();
        await connection.Running.WaitAsync(Wait, TestContext.Current.CancellationToken);

        // The port in user.cfg answered each time, so the default port was never tried.
        Assert.Equal([50051, 50051, 50051], _ports);
        // The two calls that answered ended; the third never answered.
        Assert.Equal(2, ended);
        Assert.Equal(["1", "2"], _frames.Select(frame => string.Join(" ", frame)));
        Assert.Contains("ended after 1 frames", Log, StringComparison.Ordinal);
        // The server's text is input from the game, so the log names only the exception's type (DATA-6).
        Assert.Contains("WARN The telemetry stream on port 50051 ended after 1 frames: GrpcException", Log, StringComparison.Ordinal);
        Assert.DoesNotContain("shutting down", Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_TheConnectionBreakingOff_IsNoWarningAndConnectsAgain()
    {
        var reconnected = new TaskCompletionSource();
        var calls = 0;
        using var connection = Connection(async (_, cancellationToken) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                return FakeGrpc.Response(new TrickleStream(FakeGrpc.Body([1]), breaks: true), status: null);
            }

            reconnected.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        });

        connection.Start(Live);
        await reconnected.Task.WaitAsync(Wait, TestContext.Current.CancellationToken);
        connection.Stop();
        await connection.Running.WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.Single(_frames);
        Assert.Contains("INFO The telemetry stream on port 50051 broke off after 1 frames: ", Log, StringComparison.Ordinal);
        Assert.DoesNotContain("The request was aborted", Log, StringComparison.Ordinal);
        Assert.DoesNotContain("WARN", Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_FaultyStreamsInARow_WaitLongerEachTimeUntilOneEndsCleanly()
    {
        var reconnected = new TaskCompletionSource();
        var calls = 0;
        using var connection = Connection(async (_, cancellationToken) =>
        {
            switch (Interlocked.Increment(ref calls))
            {
                case 1 or 2 or 3 or 5:
                    return FakeGrpc.Response(FakeGrpc.Body(), status: 13, message: "MARKER-STATUS");
                case 4:
                    return FakeGrpc.Response(FakeGrpc.Body([1]));
                default:
                    reconnected.TrySetResult();
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                    throw new InvalidOperationException();
            }
        });

        connection.Start(Live);
        await reconnected.Task.WaitAsync(Wait, TestContext.Current.CancellationToken);
        connection.Stop();
        await connection.Running.WaitAsync(Wait, TestContext.Current.CancellationToken);

        // 10, 20 and 40 s after three faults in a row; the clean end at the fourth resets the wait.
        Assert.Equal(
            [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(40), TelemetryConnection.RetryDelay, TimeSpan.FromSeconds(10)],
            _delays);
        Assert.Contains("tried again in 40 s, after 3 faulty streams in a row", Log, StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_AFaultTakingAFrame_EndsOnlyThatStream()
    {
        var reconnected = new TaskCompletionSource();
        var calls = 0;
        _faultOnFirstFrame = true;
        using var connection = Connection(async (_, cancellationToken) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                return FakeGrpc.Response(FakeGrpc.Body([1], [2]));
            }

            reconnected.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        });

        connection.Start(Live);
        await reconnected.Task.WaitAsync(Wait, TestContext.Current.CancellationToken);
        connection.Stop();
        await connection.Running.WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.Equal([TimeSpan.FromSeconds(10)], _delays);
        Assert.Contains("ended after 1 frames: InvalidOperationException", Log, StringComparison.Ordinal);
        Assert.DoesNotContain("connection failed", Log, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 10)]
    [InlineData(4, 80)]
    [InlineData(5, 120)]
    [InlineData(1000, 120)]
    public void FaultDelay_DoublesForEachFaultUpToTwoMinutes(int faults, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), TelemetryConnection.FaultDelay(faults));

    [Fact]
    public async Task Stop_WhileTheStreamWaitsForFrames_EndsTheRun()
    {
        var answered = new TaskCompletionSource<int>();
        using var connection = Connection((_, _) => Task.FromResult(FakeGrpc.Response(new EndlessStream())));
        connection.Answered += (_, port) => answered.TrySetResult(port);

        connection.Start(Live);
        Assert.Equal(50051, await answered.Task.WaitAsync(Wait, TestContext.Current.CancellationToken));
        connection.Stop();
        await connection.Running.WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.Empty(_frames);
        Assert.Empty(_delays);
    }

    [Fact]
    public async Task Stop_WhileTheStreamWaitsForFrames_IsNoFaultOfTheStream()
    {
        var answered = new TaskCompletionSource<int>();
        using var connection = Connection((_, _) => Task.FromResult(FakeGrpc.Response(new EndlessStream())));
        connection.Answered += (_, port) => answered.TrySetResult(port);

        connection.Start(Live);
        await answered.Task.WaitAsync(Wait, TestContext.Current.CancellationToken);
        connection.Stop();
        await connection.Running.WaitAsync(Wait, TestContext.Current.CancellationToken);

        // The stop's cancellation passes the last filter, which takes only a fault, and ends the run.
        Assert.DoesNotContain("ended after", Log, StringComparison.Ordinal);
        Assert.Contains("The telemetry connection stopped", Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_ABuildWithoutTheStream_CallsNothing()
    {
        using var connection = Connection((_, _) => throw new InvalidOperationException("No call was expected."), ProtoSchema.Empty);

        connection.Start(Live);
        await connection.Running.WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.Empty(_ports);
        Assert.Contains("has no telemetry stream", Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_TheSameInstallAgain_KeepsTheRun()
    {
        using var connection = Connection((_, _) => Task.FromResult(FakeGrpc.Response(new EndlessStream())));

        connection.Start(Live);
        var run = connection.Running;
        connection.Start(Live);

        Assert.Same(run, connection.Running);
        connection.Stop();
        await run.WaitAsync(Wait, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Start_TheSameInstallAfterTheRunFailed_StartsANewRun()
    {
        var loads = 0;
        using var connection = new TelemetryConnection(
            (_, _) => Interlocked.Increment(ref loads) == 1
                ? throw new IOException("MARKER-LOAD")
                : Task.FromResult(ProtoSchema.Empty),
            _ => [50051],
            _ => throw new InvalidOperationException("No call was expected."),
            (_, _) => Task.CompletedTask,
            (_, _) => { },
            _log);

        connection.Start(Live);
        var failed = connection.Running;
        await failed.WaitAsync(Wait, TestContext.Current.CancellationToken);
        connection.Start(Live);
        await connection.Running.WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.NotSame(failed, connection.Running);
        Assert.Equal(2, loads);
        Assert.Contains("The telemetry connection failed: IOException", Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_TheSameInstallAfterABuildWithoutTheStream_KeepsTheEndedRun()
    {
        var loads = 0;
        using var connection = new TelemetryConnection(
            (_, _) =>
            {
                Interlocked.Increment(ref loads);
                return Task.FromResult(ProtoSchema.Empty);
            },
            _ => [50051],
            _ => throw new InvalidOperationException("No call was expected."),
            (_, _) => Task.CompletedTask,
            (_, _) => { },
            _log);

        connection.Start(Live);
        var ended = connection.Running;
        await ended.WaitAsync(Wait, TestContext.Current.CancellationToken);
        connection.Start(Live);

        // The build has no stream for as long as it is installed, so it is not loaded and logged again.
        Assert.Same(ended, connection.Running);
        Assert.Equal(1, loads);
    }

    [Fact]
    public async Task Start_AStreamEndedSubscriberThrowing_IsLoggedAndTheRunGoesOn()
    {
        var reconnected = new TaskCompletionSource();
        var calls = 0;
        using var connection = Connection(async (_, cancellationToken) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                return FakeGrpc.Response(FakeGrpc.Body([1]));
            }

            reconnected.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        });
        connection.StreamEnded += () => throw new InvalidOperationException("MARKER-SUBSCRIBER");

        connection.Start(Live);
        await reconnected.Task.WaitAsync(Wait, TestContext.Current.CancellationToken);
        connection.Stop();
        await connection.Running.WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.Contains("ERROR A subscriber to the end of the telemetry stream failed: InvalidOperationException", Log, StringComparison.Ordinal);
        Assert.DoesNotContain("connection failed", Log, StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", Log, StringComparison.Ordinal);
    }

    private string Log => _logText.ToString();

    /// <summary>
    /// A connection to fake servers on the ports 50051, from user.cfg, and 2942, each answering with
    /// <paramref name="respond"/>, and delays that return at once.
    /// </summary>
    private TelemetryConnection Connection(Func<int, CancellationToken, Task<HttpResponseMessage>> respond, ProtoSchema? schema = null) =>
        new(
            (_, _) => Task.FromResult(schema ?? TelemetrySchema()),
            _ => [50051, TelemetryPorts.Default],
            port => new GrpcClient(
                new FakeGrpcHandler((_, cancellationToken) =>
                {
                    lock (_ports)
                    {
                        _ports.Add(port);
                    }

                    return respond(port, cancellationToken);
                }),
                new Uri($"http://127.0.0.1:{port}/")),
            (delay, _) =>
            {
                lock (_delays)
                {
                    _delays.Add(delay);
                }

                return Task.CompletedTask;
            },
            (_, frame) =>
            {
                lock (_frames)
                {
                    _frames.Add(frame.ToArray());
                    if (_faultOnFirstFrame && _frames.Count == 1)
                    {
                        throw new InvalidOperationException("MARKER-FAULT");
                    }
                }
            },
            _log);
}
