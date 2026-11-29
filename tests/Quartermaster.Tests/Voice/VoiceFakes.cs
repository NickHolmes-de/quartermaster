using Quartermaster.Game.Input;
using Quartermaster.Voice.Audio;
using Quartermaster.Voice.Buttons;

namespace Quartermaster.Tests.Voice;

/// <summary>Stands in for Raw Input: a test raises the buttons' events itself.</summary>
internal sealed class FakeButtonReader : IButtonReader
{
    private Action<ButtonEvent>? _changed;

    public PushToTalkButtons? Buttons { get; private set; }

    public int Starts { get; private set; }

    public bool Reading => _changed is not null;

    public bool FailToStart { get; set; }

    public void Start(PushToTalkButtons buttons, Action<ButtonEvent> changed)
    {
        if (FailToStart)
        {
            throw new System.ComponentModel.Win32Exception(5);
        }

        Buttons = buttons;
        Starts++;
        _changed = changed;
    }

    public void StopReading() => _changed = null;

    /// <summary>Raises an event, as the reader's thread would; nothing while the reader is stopped.</summary>
    public void Raise(PushToTalkMode mode, ButtonEventKind kind) => _changed?.Invoke(new ButtonEvent(mode, kind));
}

/// <summary>Stands in for WASAPI: a test hands the open capture its samples.</summary>
internal sealed class FakeMicrophone : IMicrophone
{
    private SamplesHandler? _samples;

    public int Opens { get; private set; }

    public bool IsOpen => _samples is not null;

    /// <summary>The error the next open fails with; null for none.</summary>
    public MicrophoneException? Failure { get; set; }

    /// <summary>What happened to the microphone and the mute key, in order, shared with <see cref="FakeChatMute"/>.</summary>
    public List<string>? Order { get; set; }

    public IDisposable Open(SamplesHandler samples)
    {
        if (Failure is { } failure)
        {
            throw failure;
        }

        Opens++;
        _samples = samples;
        Order?.Add("microphone open");
        return new Capture(this);
    }

    /// <summary>Delivers <paramref name="count"/> samples of <paramref name="value"/>, as the capture's thread would.</summary>
    public void Deliver(int count, short value = 1000)
    {
        var samples = new short[count];
        Array.Fill(samples, value);
        _samples?.Invoke(samples);
    }

    private sealed class Capture(FakeMicrophone microphone) : IDisposable
    {
        public void Dispose()
        {
            microphone._samples = null;
            microphone.Order?.Add("microphone closed");
        }
    }
}

/// <summary>Stands in for the mute key.</summary>
internal sealed class FakeChatMute : IChatMute
{
    public MuteOutcome Outcome { get; set; } = MuteOutcome.Sent;

    public bool IsDown { get; private set; }

    public List<string>? Order { get; set; }

    public MuteOutcome Down()
    {
        if (Outcome == MuteOutcome.Sent)
        {
            IsDown = true;
            Order?.Add("mute down");
        }

        return Outcome;
    }

    public void Up()
    {
        if (IsDown)
        {
            IsDown = false;
            Order?.Add("mute up");
        }
    }
}

/// <summary>Stands in for <c>SendInput</c>, keeping each step sent.</summary>
internal sealed class FakeGameKeyboard : IGameKeyboard
{
    public List<InputStep> Sent { get; } = [];

    public bool Refuse { get; set; }

    public bool GameHasFocus() => true;

    public bool Send(IReadOnlyList<InputStep> steps)
    {
        if (Refuse)
        {
            return false;
        }

        Sent.AddRange(steps);
        return true;
    }
}

/// <summary>A clock whose timers fire only when a test fires them.</summary>
internal sealed class TimerTime : TimeProvider
{
    private readonly List<FakeTimer> _timers = [];
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _ticks;

    public void Advance(TimeSpan by) => _ticks += by.Ticks;

    /// <summary>When the last timer created was due.</summary>
    public TimeSpan LastDue { get; private set; }

    /// <summary>The timers not disposed.</summary>
    public int Pending
    {
        get
        {
            lock (_timers)
            {
                return _timers.Count(t => !t.Disposed);
            }
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        LastDue = dueTime;
        var timer = new FakeTimer(callback, state);
        lock (_timers)
        {
            _timers.Add(timer);
        }

        return timer;
    }

    /// <summary>Fires every timer not disposed.</summary>
    public void FireAll()
    {
        FakeTimer[] timers;
        lock (_timers)
        {
            timers = [.. _timers.Where(t => !t.Disposed)];
        }

        foreach (var timer in timers)
        {
            timer.Fire();
        }
    }

    private sealed class FakeTimer(TimerCallback callback, object? state) : ITimer
    {
        public bool Disposed { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period) => !Disposed;

        public void Fire() => callback(state);

        public void Dispose() => Disposed = true;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
