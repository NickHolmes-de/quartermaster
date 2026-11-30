using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Scheduling;

namespace Quartermaster.Tests.App;

public sealed class AppShutdownTests : IDisposable
{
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
        var scheduler = new Scheduler(_dispatcher, TimeProvider.System, _log);
        var writer = new LedgerWriter(Path.Combine(_folder, LedgerFile.FileName), Task.Delay, _log);
        _shutdown = new AppShutdown(
            _dispatcher,
            scheduler,
            writer,
            _log,
            () => Step("stop reading"),
            () =>
            {
                // The connection posts the frames it already decoded before it says it has stopped.
                Step("reading stopped");
                _dispatcher.Post(() => Step("last frame"));
                return _readingStopped.Task;
            },
            () => Step("stop recording"),
            () => Step("tray closed"));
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
        _shutdown.StartLoops(_ => ValueTask.CompletedTask);

        await _shutdown.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await _shutdown.LoopsEnded.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(["stop reading", "reading stopped", "last frame", "stop recording", "tray closed"], Steps());
        Assert.Contains("The app stopped, with 0 records written and 0 left unwritten", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ShutdownAsync_CalledTwice_TakesTheStepsOnce()
    {
        _shutdown.StartLoops(_ => ValueTask.CompletedTask);

        await Task.WhenAll(_shutdown.ShutdownAsync(), _shutdown.ShutdownAsync()).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(["stop reading", "reading stopped", "last frame", "stop recording", "tray closed"], Steps());
    }

    [Fact]
    public async Task ShutdownAsync_BeforeTheLoopsStart_WaitsForThem()
    {
        bool? stoppedBefore = null;
        _dispatcher.Post(() => stoppedBefore = _shutdown.Stopped);
        var shutdown = _shutdown.ShutdownAsync();
        Assert.True(_shutdown.HasBegun);
        Assert.False(shutdown.IsCompleted);

        _shutdown.StartLoops(_ => ValueTask.CompletedTask);
        await shutdown.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // The item was posted before the first step, so it ran before Stopped was set.
        Assert.False(stoppedBefore);
        Assert.Equal(["stop reading", "reading stopped", "last frame", "stop recording", "tray closed"], Steps());
    }

    [Fact]
    public async Task ShutdownAsync_AnItemPostedAfterTheFirstStep_SeesStopped()
    {
        _shutdown.StartLoops(_ => ValueTask.CompletedTask);
        await _shutdown.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.True(_shutdown.Stopped);
    }

    [Fact]
    public async Task ShutdownAsync_AFirstStepThatThrows_IsLoggedAndTheTrayStillCloses()
    {
        var shutdown = new AppShutdown(
            _dispatcher,
            new Scheduler(_dispatcher, TimeProvider.System, _log),
            new LedgerWriter(Path.Combine(_folder, LedgerFile.FileName), Task.Delay, _log),
            _log,
            () => throw new InvalidOperationException("stuck"),
            () => Task.CompletedTask,
            () => Step("stop recording"),
            () => Step("tray closed"));
        shutdown.StartLoops(_ => ValueTask.CompletedTask);

        await shutdown.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        shutdown.Dispose();

        Assert.Contains("A work item failed", _logText.ToString(), StringComparison.Ordinal);
        Assert.Equal(["stop recording", "tray closed"], Steps());
    }

    [Fact]
    public async Task ShutdownAsync_StepsThatHang_EndWithinOneDeadline()
    {
        var deadline = TimeSpan.FromSeconds(1);
        var never = new TaskCompletionSource();
        var readingStops = false;
        var shutdown = new AppShutdown(
            _dispatcher,
            new Scheduler(_dispatcher, TimeProvider.System, _log),
            new LedgerWriter(Path.Combine(_folder, LedgerFile.FileName), Task.Delay, _log),
            _log,
            () =>
            {
                Volatile.Write(ref readingStops, true);
                Step("stop reading");
            },
            () => never.Task,
            () => Step("stop recording"),
            () => Step("tray closed"),
            deadline);
        // The last batch's write never ends, as a ledger on a disk that hangs, and the connection never stops.
        shutdown.StartLoops(_ => Volatile.Read(ref readingStops) ? new ValueTask(never.Task) : ValueTask.CompletedTask);
        var timer = System.Diagnostics.Stopwatch.StartNew();

        await shutdown.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        shutdown.Dispose();

        // Each step waits only for the time left, so that the whole fits inside the one deadline, with room to spare.
        Assert.InRange(timer.Elapsed, deadline, deadline + TimeSpan.FromSeconds(1));
        Assert.Equal(["stop reading", "tray closed"], Steps());
        Assert.Contains("The last records were not written in time", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Deadline_FitsInsideTheEndOfTheSessionsWait() =>
        Assert.True(AppShutdown.Deadline < AppShutdown.EndSessionWait);

    [Fact]
    public void HasBegun_BeforeAShutdown_IsFalse()
    {
        Assert.False(_shutdown.HasBegun);
    }

    private void Step(string step)
    {
        lock (_steps)
        {
            _steps.Add(step);
        }
    }

    private List<string> Steps()
    {
        lock (_steps)
        {
            return [.. _steps];
        }
    }
}
