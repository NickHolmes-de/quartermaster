namespace Quartermaster.Scheduling;

/// <summary>
/// One periodic job of the scheduler, which runs only while it is active, so that an idle job costs nothing.
/// Its state is changed only on the dispatcher.
/// </summary>
internal sealed class ScheduledJob
{
    private readonly Scheduler _scheduler;
    private bool _active;
    private TimeSpan _interval;

    internal ScheduledJob(Scheduler scheduler, string name, TimeSpan interval, Action run)
    {
        _scheduler = scheduler;
        Name = name;
        _interval = interval;
        Run = run;
    }

    public string Name { get; }

    /// <summary>
    /// The time between runs. A changed interval makes the job due at once, so that it takes effect without
    /// waiting out the old one.
    /// </summary>
    public TimeSpan Interval
    {
        get => _interval;
        set
        {
            if (_interval == value)
            {
                return;
            }

            _interval = value;
            NextDue = null;
            _scheduler.Wake();
        }
    }

    /// <summary>
    /// Whether the job runs. A job that becomes active runs at once, so that its reading is current.
    /// </summary>
    public bool IsActive
    {
        get => _active;
        set
        {
            if (_active == value)
            {
                return;
            }

            _active = value;
            if (value)
            {
                NextDue = null;
            }

            _scheduler.Wake();
        }
    }

    internal Action Run { get; }

    /// <summary>
    /// When the job runs next, or null for at once.
    /// </summary>
    internal DateTimeOffset? NextDue { get; set; }
}
