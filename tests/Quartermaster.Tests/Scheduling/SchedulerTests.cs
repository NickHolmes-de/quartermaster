using Quartermaster.Logging;
using Quartermaster.Scheduling;

namespace Quartermaster.Tests.Scheduling;

public class SchedulerTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly Scheduler _scheduler;
    private readonly List<string> _ran = [];

    public SchedulerTests()
    {
        var log = new AppLog(TextWriter.Null, TimeProvider.System, profile: null);
        _scheduler = new Scheduler(new Dispatcher(log), TimeProvider.System, log);
    }

    [Fact]
    public void RunDue_NoActiveJob_RunsNothingAndNeedsNoWake()
    {
        Add("stats", 1);

        Assert.Null(_scheduler.RunDue(Start));
        Assert.Empty(_ran);
    }

    [Fact]
    public void RunDue_ActiveAndInactiveJobs_RunsOnlyTheActive()
    {
        Add("stats", 1).IsActive = true;
        Add("log", 1);

        _scheduler.RunDue(Start);

        Assert.Equal(["stats"], _ran);
    }

    [Fact]
    public void RunDue_AJobThatRan_RunsAgainOnlyAfterItsInterval()
    {
        Add("check", 5).IsActive = true;

        Assert.Equal(Start.AddSeconds(5), _scheduler.RunDue(Start));
        Assert.Equal(Start.AddSeconds(5), _scheduler.RunDue(Start.AddSeconds(4)));
        _scheduler.RunDue(Start.AddSeconds(5));

        Assert.Equal(["check", "check"], _ran);
    }

    [Fact]
    public void RunDue_TwoActiveJobs_ReturnsTheSoonerDueTime()
    {
        Add("check", 5).IsActive = true;
        Add("stats", 1).IsActive = true;

        Assert.Equal(Start.AddSeconds(1), _scheduler.RunDue(Start));
    }

    [Fact]
    public void RunDue_AJobDeactivatedAndActivatedAgain_RunsAtOnce()
    {
        var job = Add("stats", 10);
        job.IsActive = true;
        _scheduler.RunDue(Start);

        job.IsActive = false;
        Assert.Null(_scheduler.RunDue(Start.AddSeconds(1)));
        job.IsActive = true;
        _scheduler.RunDue(Start.AddSeconds(2));

        Assert.Equal(["stats", "stats"], _ran);
    }

    [Fact]
    public void RunActiveNow_AfterAJobRan_RunsItAtOnce()
    {
        Add("stats", 10).IsActive = true;
        _scheduler.RunDue(Start);

        _scheduler.RunActiveNow();
        _scheduler.RunDue(Start.AddSeconds(1));

        Assert.Equal(["stats", "stats"], _ran);
    }

    [Fact]
    public void RunDue_AJobThatThrows_StillRunsTheOthers()
    {
        _scheduler.Add("broken", TimeSpan.FromSeconds(1), () => throw new InvalidOperationException("The job fails.")).IsActive = true;
        Add("stats", 1).IsActive = true;

        _scheduler.RunDue(Start);

        Assert.Equal(["stats"], _ran);
    }

    [Fact]
    public async Task RunAsync_AnActiveJob_RunsOnTheDispatcher()
    {
        var log = new AppLog(TextWriter.Null, TimeProvider.System, profile: null);
        var dispatcher = new Dispatcher(log);
        var scheduler = new Scheduler(dispatcher, TimeProvider.System, log);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var job = scheduler.Add("once", TimeSpan.FromHours(1), () => dispatcher.Complete());
        job.IsActive = true;

        var scheduling = scheduler.RunAsync(stop.Token);
        await dispatcher.RunAsync(_ => ValueTask.CompletedTask, TestContext.Current.CancellationToken);
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scheduling);
    }

    private ScheduledJob Add(string name, int seconds) =>
        _scheduler.Add(name, TimeSpan.FromSeconds(seconds), () => _ran.Add(name));
}
