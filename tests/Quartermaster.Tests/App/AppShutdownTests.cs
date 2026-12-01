using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Scheduling;

namespace Quartermaster.Tests.App;

public sealed class AppShutdownTests : IDisposable
{
    private static readonly string[] AllSteps =
        ["stop reading", "reading stopped", "last frame", "stop recording", "queue ended", "voice freed", "tray closed"];

    private readonly StringWriter _logText = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly AppLog _log;
    private readonly Dispatcher _dispatcher;
    private readonly AppShutdown _shutdown;
    private readonly List<string> _steps = [];
    private readonly TaskCompletionSource _readingStopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public AppShutdownTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _dispatcher = new Dispatcher(_log);
        _shutdown = Shutdown(
            [new("reading", () => Step("stop reading"))],
            () =>
            {
                // The connection posts the frames it already decoded before it says it has stopped.
                Step("reading stopped");
                _dispatcher.Post(() => Step("last frame"));
                return _readingStopped.Task;
            });
        _readingStopped.SetResult();
    }

    public void Dispose()
    {
        _shutdown.Dispose();
        _logText.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task ShutdownAsync_TakesTheStepsInOrderAndEndsTheLoops()
    {
        _shutdown.StartLoops(_ => ValueTask.CompletedTask, QueueThatEnds);

        await _shutdown.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await _shutdown.LoopsEnded.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(AllSteps, Steps());
        Assert.Contains("The app stopped, with 0 records written and 0 left unwritten", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ShutdownAsync_CalledTwice_TakesTheStepsOnce()
    {
        _shutdown.StartLoops(_ => ValueTask.CompletedTask, QueueThatEnds);

        await Task.WhenAll(_shutdown.ShutdownAsync(), _shutdown.ShutdownAsync()).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(AllSteps, Steps());
    }

    [Fact]
    public async Task ShutdownAsync_BeforeTheLoopsStart_WaitsForThem()
    {
        bool? stoppedBefore = null;
        _dispatcher.Post(() => stoppedBefore = _shutdown.Stopped);
        var shutdown = _shutdown.ShutdownAsync();
        Assert.True(_shutdown.HasBegun);
        Assert.False(shutdown.IsCompleted);

        _shutdown.StartLoops(_ => ValueTask.CompletedTask, QueueThatEnds);
        await shutdown.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // The item was posted before the first step, so it ran before Stopped was set.
        Assert.False(stoppedBefore);
        Assert.Equal(AllSteps, Steps());
    }

    [Fact]
    public async Task ShutdownAsync_AnItemPostedAfterTheFirstStep_SeesStopped()
    {
        _shutdown.StartLoops(_ => ValueTask.CompletedTask, QueueThatEnds);
        await _shutdown.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.True(_shutdown.Stopped);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ShutdownAsync_OnePartsStepThrows_TheOthersStillRunAndItIsLoggedByItsName(int throwing)
    {
        string[] parts = ["the detection", "push-to-talk", "the input queue"];
        var shutdown = Shutdown(
            [.. parts.Select((part, i) => new ShutdownStep(part, () =>
            {
                if (i == throwing)
                {
                    throw new InvalidOperationException("stuck");
                }

                Step(part);
            }))],
            () => Task.CompletedTask);
        shutdown.StartLoops(_ => ValueTask.CompletedTask, QueueThatEnds);

        await shutdown.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        shutdown.Dispose();

        Assert.Equal([.. parts.Where((_, i) => i != throwing), "stop recording", "queue ended", "voice freed", "tray closed"], Steps());
        Assert.Contains($"The shutdown's step for {parts[throwing]} failed: InvalidOperationException", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("stuck", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ShutdownAsync_StepsThatHang_EndWithinOneDeadline()
    {
        var deadline = TimeSpan.FromSeconds(1);
        var never = new TaskCompletionSource();
        var readingStops = false;
        var shutdown = Shutdown(
            [
                new("reading", () =>
                {
                    Volatile.Write(ref readingStops, true);
                    Step("stop reading");
                }),
            ],
            () => never.Task,
            releaseVoice: () => never.Task,
            deadline: deadline);
        // The last batch's write never ends, as a ledger on a disk that hangs, the connection never stops, the queue
        // holds a key down until it is cancelled, and voice is never freed.
        shutdown.StartLoops(_ => Volatile.Read(ref readingStops) ? new ValueTask(never.Task) : ValueTask.CompletedTask, QueueThatHolds);
        var timer = System.Diagnostics.Stopwatch.StartNew();

        await shutdown.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        shutdown.Dispose();

        // Each step waits only for the time left, so that the whole fits inside the one deadline, with room to spare.
        Assert.InRange(timer.Elapsed, deadline, deadline + AppShutdown.LetGoWait + TimeSpan.FromSeconds(1));
        Assert.Equal(["stop reading", "key up", "tray closed"], StepsAfterTheKeyDown());
        Assert.Contains("The last records were not written in time", _logText.ToString(), StringComparison.Ordinal);
        Assert.Contains("The input queue did not end in time, so it was cancelled", _logText.ToString(), StringComparison.Ordinal);
        Assert.Contains("Voice was not freed in time", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ShutdownAsync_TheQueueStillSending_LetsItsKeysUpWithinTheDeadline()
    {
        var deadline = TimeSpan.FromSeconds(1);
        // Voice's release gets no time once the queue has had it all, so it is left out of the steps.
        var shutdown = Shutdown([new("reading", () => Step("stop reading"))], () => Task.CompletedTask, () => Task.CompletedTask, deadline);
        shutdown.StartLoops(_ => ValueTask.CompletedTask, QueueThatHolds);
        var timer = System.Diagnostics.Stopwatch.StartNew();

        await shutdown.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        shutdown.Dispose();

        // The ledger's write came first, and the key went up before the tray closed. The deadline's timer
        // runs on Windows' timer tick (about 15.6 ms), not on the stopwatch's clock, so it may fire a little early.
        var timerTick = TimeSpan.FromMilliseconds(50);
        Assert.InRange(timer.Elapsed, deadline - timerTick, deadline + AppShutdown.LetGoWait + TimeSpan.FromSeconds(1));
        Assert.Equal(["stop reading", "stop recording", "key up", "tray closed"], StepsAfterTheKeyDown());
    }

    [Fact]
    public void Deadline_WithTheLetGo_FitsInsideTheEndOfTheSessionsWait() =>
        Assert.True(AppShutdown.Deadline + AppShutdown.LetGoWait < AppShutdown.EndSessionWait);

    [Fact]
    public void HasBegun_BeforeAShutdown_IsFalse()
    {
        Assert.False(_shutdown.HasBegun);
    }

    private AppShutdown Shutdown(
        IReadOnlyList<ShutdownStep> stopReading,
        Func<Task> readingStopped,
        Func<Task>? releaseVoice = null,
        TimeSpan? deadline = null) =>
        new(
            _dispatcher,
            new Scheduler(_dispatcher, TimeProvider.System, _log),
            new LedgerWriter(Path.Combine(_folder, LedgerFile.FileName), Task.Delay, _log),
            _log,
            stopReading,
            readingStopped,
            () => Step("stop recording"),
            releaseVoice ?? (() =>
            {
                Step("voice freed");
                return Task.CompletedTask;
            }),
            () => Step("tray closed"),
            deadline);

    /// <summary>A queue still sending until the recorder has stopped, which then ends.</summary>
    private async Task QueueThatEnds(CancellationToken cancellation)
    {
        while (!Steps().Contains("stop recording"))
        {
            await Task.Delay(10, cancellation);
        }

        Step("queue ended");
    }

    /// <summary>A queue holding a key down for longer than the deadline, which it lets go of when cancelled.</summary>
    private async Task QueueThatHolds(CancellationToken cancellation)
    {
        Step("key down");
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellation);
        }
        finally
        {
            Step("key up");
        }
    }

    private void Step(string step)
    {
        lock (_steps)
        {
            _steps.Add(step);
        }
    }

    /// <summary>The steps, but for the queue's key down, which the queue's loop takes as it starts, before or after the first step.</summary>
    private List<string> StepsAfterTheKeyDown()
    {
        var steps = Steps();
        Assert.Contains("key down", steps);
        steps.Remove("key down");
        return steps;
    }

    private List<string> Steps()
    {
        lock (_steps)
        {
            return [.. _steps];
        }
    }
}
