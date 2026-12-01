using System.Diagnostics;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Scheduling;

namespace Quartermaster.App;

/// <summary>One part's step at the shutdown, run on its own, so that its failure costs no other part its step.</summary>
/// <param name="Name">The part, as the log names it when its step fails; never a value.</param>
internal sealed record ShutdownStep(string Name, Action Run);

/// <summary>
/// The background app's loops and their end (docs/app.md "Shutting Down"): runs the dispatcher, the scheduler and the
/// input queue, owns their cancellation, and takes the shutdown's steps once, whichever way the app ended.
/// </summary>
/// <param name="stopReading">The first step's parts, run on the dispatcher, each on its own: the ledger's sources
/// first (the detection, <c>Game.log</c>, the telemetry connection), then voice's that must happen early (the mute key
/// up, the capture closed, the buttons no longer read) and the input queue's completion.</param>
/// <param name="readingStopped">Completes once the telemetry connection has posted the frames it already decoded.</param>
/// <param name="stopRecording">The second step, run on the dispatcher after those frames: the recorder stops.</param>
/// <param name="releaseVoice">Run after the ledger's last write, off the dispatcher: voice's threads end and its
/// models are freed. Waited for only for the time left of the deadline.</param>
/// <param name="closeTray">Removes the tray icon, the last step.</param>
/// <param name="deadline">The time the steps may take, all together; <see cref="Deadline"/> unless a test gives another.</param>
internal sealed class AppShutdown(
    Dispatcher dispatcher,
    Scheduler scheduler,
    LedgerWriter writer,
    AppLog log,
    IReadOnlyList<ShutdownStep> stopReading,
    Func<Task> readingStopped,
    Action stopRecording,
    Func<Task> releaseVoice,
    Action closeTray,
    TimeSpan? deadline = null) : IDisposable
{
    /// <summary>
    /// How long Windows waits for the handler of <c>WM_ENDSESSION</c>, and of the console's signals, to return before
    /// it ends the process, as far as the app counts on it.
    /// </summary>
    public static readonly TimeSpan EndSessionWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The one deadline for the whole shutdown, inside <see cref="EndSessionWait"/>, with room for the input queue to
    /// let its keys go, the last log line and the tray icon's removal. Each step waits only for the time left, so that
    /// a quick first step leaves the ledger's write more time.
    /// </summary>
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(4.5);

    /// <summary>
    /// How long the input queue is waited for once it is cancelled at the deadline: it then only lets go of the keys
    /// down, which takes no wait.
    /// </summary>
    public static readonly TimeSpan LetGoWait = TimeSpan.FromSeconds(0.2);

    private readonly TimeSpan _deadline = deadline ?? Deadline;

    private readonly CancellationTokenSource _schedulerStop = new();
    private readonly CancellationTokenSource _queueStop = new();

    // The dispatcher's loop, once StartLoops has started it, so that a shutdown that began earlier waits for it.
    private readonly TaskCompletionSource<Task> _dispatcherRun = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock _gate = new();

    private Task? _shutdown;
    private Task _loops = Task.CompletedTask;
    private Task _queueRun = Task.CompletedTask;

    /// <summary>
    /// On the dispatcher: set by the shutdown's first step, so that an item the tray, a timer, the watcher or an
    /// utterance posts later does nothing. The frames and lines read before that step are not checked, since the
    /// recorder takes them before it stops. An item that may be posted before that step, such as the app's start,
    /// checks <see cref="HasBegun"/> instead.
    /// </summary>
    public bool Stopped { get; private set; }

    /// <summary>Whether a shutdown has begun, on any thread.</summary>
    public bool HasBegun
    {
        get
        {
            lock (_gate)
            {
                return _shutdown is not null;
            }
        }
    }

    /// <summary>
    /// Starts the dispatcher, which awaits <paramref name="afterBatch"/> after each batch, the scheduler, and the input
    /// queue's loop, <paramref name="queue"/>, which the shutdown cancels at the deadline, each on the thread pool.
    /// </summary>
    public void StartLoops(Func<CancellationToken, ValueTask> afterBatch, Func<CancellationToken, Task> queue)
    {
        // The queue's loop is set before the dispatcher's is handed over, so that a shutdown that waited for the
        // dispatcher's finds it.
        _queueRun = Task.Run(() => queue(_queueStop.Token));
        var dispatcherRun = Task.Run(() => dispatcher.RunAsync(afterBatch, CancellationToken.None));
        _dispatcherRun.SetResult(dispatcherRun);
        var schedulerRun = Task.Run(RunSchedulerAsync);
        _loops = Task.WhenAll(dispatcherRun, schedulerRun);
    }

    /// <summary>Completes once the dispatcher's and the scheduler's loops have ended, after the shutdown.</summary>
    public Task LoopsEnded => _loops;

    /// <summary>
    /// Stops the app; the steps run once, and a second call waits for the same ones. A shutdown that begins before
    /// the loops start waits for them.
    /// </summary>
    public Task ShutdownAsync()
    {
        lock (_gate)
        {
            return _shutdown ??= StepsAsync();
        }
    }

    public void Dispose()
    {
        _schedulerStop.Dispose();
        _queueStop.Dispose();
    }

    /// <summary>
    /// Runs <paramref name="action"/>, logging an exception by its type with <paramref name="what"/> (DATA-6), so that
    /// the steps after it still run.
    /// </summary>
    internal static void Guarded(AppLog log, string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            log.Error($"{what} failed", e);
        }
    }

    private async Task RunSchedulerAsync()
    {
        try
        {
            await scheduler.RunAsync(_schedulerStop.Token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task StepsAsync()
    {
        // Run past the caller's lock, so that the steps never run under it.
        await Task.Yield();
        var started = Stopwatch.GetTimestamp();
        try
        {
            // 1. Nothing new is read: each part's step on its own, so that one that throws costs no other its step.
            await _schedulerStop.CancelAsync();
            var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            dispatcher.Post(() =>
            {
                Stopped = true;
                foreach (var step in stopReading)
                {
                    Guarded(log, $"The shutdown's step for {step.Name}", step.Run);
                }

                stopped.SetResult();
            });
            await stopped.Task.WaitAsync(Left(started));

            // The frames the connection already decoded are posted before the recorder stops.
            await readingStopped().WaitAsync(Left(started));
        }
        catch (Exception e)
        {
            log.Error("The app did not stop cleanly", e);
        }
        finally
        {
            // 2. The recorder stops, in an item after those frames, whether or not the steps before it did; the
            // dispatcher runs it before it completes.
            dispatcher.Post(stopRecording);

            // 3. The dispatcher completes: the items already posted run, and the last batch is written.
            dispatcher.Complete();
            try
            {
                var run = await _dispatcherRun.Task.WaitAsync(Left(started));
                await run.WaitAsync(Left(started));
            }
            catch (Exception e) when (e is TimeoutException or OperationCanceledException)
            {
                log.Warning("The last records were not written in time");
            }

            // 4. The input queue sends what was queued before the first step completed it, for the time left, and is
            // then cancelled, so that it lets go of every key down.
            await EndQueueAsync(started);

            // 5. Voice's threads end and its models are freed, for the time left; what is still running then is left
            // to the process's end.
            await ReleaseVoiceAsync(started);

            // 6. The log says the app stopped, and the tray icon is removed.
            log.Info($"The app stopped, with {writer.Written} records written and {writer.Unwritten} left unwritten");
            closeTray();
        }
    }

    private async Task EndQueueAsync(long started)
    {
        try
        {
            await _queueRun.WaitAsync(Left(started));
            return;
        }
        catch (TimeoutException)
        {
            log.Warning("The input queue did not end in time, so it was cancelled");
        }
        catch (Exception e)
        {
            // Its loop ended with an exception of its own, and is not waited for again.
            log.Error("The input queue failed", e);
            return;
        }

        await _queueStop.CancelAsync();
        try
        {
            await _queueRun.WaitAsync(LetGoWait);
        }
        catch (OperationCanceledException)
        {
        }
        catch (TimeoutException)
        {
            log.Warning("The input queue did not let go in time");
        }
        catch (Exception e)
        {
            log.Error("The input queue failed", e);
        }
    }

    private async Task ReleaseVoiceAsync(long started)
    {
        try
        {
            await Task.Run(releaseVoice).WaitAsync(Left(started));
        }
        catch (TimeoutException)
        {
            log.Info("Voice was not freed in time, and is left to the process's end");
        }
        catch (Exception e)
        {
            log.Error("Freeing voice failed", e);
        }
    }

    /// <summary>The time left of the deadline since <paramref name="started"/>; none once it has passed.</summary>
    private TimeSpan Left(long started)
    {
        var left = _deadline - Stopwatch.GetElapsedTime(started);
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }
}
