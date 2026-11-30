using Quartermaster.Scheduling;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.App;

/// <summary>
/// Lets time pass for the callouts' rules (docs/voice.md "The Rules"): a job of the scheduler feeds a
/// <see cref="CalloutTick"/> every second while voice is on and the telemetry's stream is up, since a frame reaches
/// the rules only when its facts change, and the hydrogen only at a step of 0.01. So the 15 seconds' hold and the 30
/// seconds' gap pass in steady flight too. Its state is changed only on the dispatcher, where the job runs.
/// </summary>
internal sealed class CalloutClock
{
    /// <summary>How often time passes for the rules.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly ScheduledJob _job;
    private bool _voiceOn;
    private bool _streamUp;

    /// <param name="feed">Feeds the rules, as the frames do.</param>
    public CalloutClock(Scheduler scheduler, TimeProvider time, Action<CalloutInput> feed) =>
        _job = scheduler.Add("callout tick", Interval, () => feed(new CalloutTick(time.GetUtcNow())));

    /// <summary>Whether the clock runs: voice on and the stream up.</summary>
    public bool Running => _job.IsActive;

    /// <summary>Voice switched on or off.</summary>
    public void Voice(bool on)
    {
        _voiceOn = on;
        Update();
    }

    /// <summary>The telemetry's stream came up or went down.</summary>
    public void Stream(bool up)
    {
        _streamUp = up;
        Update();
    }

    private void Update() => _job.IsActive = _voiceOn && _streamUp;
}
