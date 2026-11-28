using System.Threading.Channels;
using Quartermaster.Logging;

namespace Quartermaster.Scheduling;

/// <summary>
/// The one loop that runs every periodic job. It sleeps until the
/// next active job is due, and with no active job it does not wake at all. The jobs run on the dispatcher.
/// </summary>
internal sealed class Scheduler(Dispatcher dispatcher, TimeProvider time, AppLog log)
{
    private readonly List<ScheduledJob> _jobs = [];

    // One pending wake is enough: the loop works out the next due time afresh each time it wakes.
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    /// <summary>
    /// Adds a job, inactive until a part sets <see cref="ScheduledJob.IsActive"/>.
    /// </summary>
    public ScheduledJob Add(string name, TimeSpan interval, Action run)
    {
        var job = new ScheduledJob(this, name, interval, run);
        _jobs.Add(job);
        return job;
    }

    /// <summary>
    /// Makes every active job due at once, as after the PC wakes from sleep.
    /// </summary>
    public void RunActiveNow()
    {
        foreach (var job in _jobs)
        {
            job.NextDue = null;
        }

        Wake();
    }

    /// <summary>
    /// Runs each active job that is due at <paramref name="now"/>, and returns when the next active job is due,
    /// or null when no job is active. A job that throws is logged, and the others still run.
    /// </summary>
    public DateTimeOffset? RunDue(DateTimeOffset now)
    {
        DateTimeOffset? next = null;
        foreach (var job in _jobs)
        {
            if (!job.IsActive)
            {
                continue;
            }

            if (job.NextDue is not { } due || due <= now)
            {
                job.NextDue = now + job.Interval;
                try
                {
                    job.Run();
                }
                catch (Exception e)
                {
                    log.Error($"The job {job.Name} failed", e);
                }
            }

            if (next is null || job.NextDue < next)
            {
                next = job.NextDue;
            }
        }

        return next;
    }

    /// <summary>
    /// Runs the jobs until <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var due = new TaskCompletionSource<DateTimeOffset?>(TaskCreationOptions.RunContinuationsAsynchronously);
            dispatcher.Post(() => due.SetResult(RunDue(time.GetUtcNow())));
            var next = await due.Task.WaitAsync(cancellationToken);

            var delay = next is { } at ? Max(at - time.GetUtcNow(), TimeSpan.Zero) : Timeout.InfiniteTimeSpan;
            using var woken = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var sleep = Task.Delay(delay, time, woken.Token);
            var wake = _wake.Reader.WaitToReadAsync(woken.Token).AsTask();
            await Task.WhenAny(sleep, wake);
            await woken.CancelAsync();
            _wake.Reader.TryRead(out _);
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>
    /// Wakes the loop, so that it works out the next due time again after a job changed.
    /// </summary>
    internal void Wake() => _wake.Writer.TryWrite(true);

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
}
