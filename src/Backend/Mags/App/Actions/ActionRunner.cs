using Mags.Logging;
using Mags.Protocol;

namespace Mags.App.Actions;

/// <summary>
/// Runs the settings window's actions in the background app, one at a time (ADR 0047 "Each action", docs/app-pipe.md
/// "The Actions"). An action asked for while one runs is refused. Each is given an ID as it starts, runs off the
/// dispatcher, and has its progress kept and sent at most 4 times a second, so that progress never fills the pipe's
/// outbox. Its end is sent with its outcome, and logged by its kind and outcome alone. Every member but
/// <see cref="Stop"/> is called on the dispatcher; the actions' progress may come from any thread.
/// </summary>
/// <param name="post">Posts an item to the dispatcher, as the pipe's events are, which does nothing once the app stops.</param>
/// <param name="send">Sends a message to the connected window, if one is; called on the dispatcher.</param>
internal sealed class ActionRunner(Action<Action> post, Action<AppMessage> send, TimeProvider time, AppLog log) : IDisposable
{
    /// <summary>The least time between two progress messages of an action, so that at most 4 are sent a second.</summary>
    public static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(250);

    // The action running, set and cleared on the dispatcher, read by Stop on any thread.
    private volatile Running? _running;
    private int _lastId;

    /// <summary>Raised on the dispatcher as an action ends, with its kind and outcome, once its end has been sent.</summary>
    public event Action<ActionKind, ActionOutcome>? Ended;

    /// <summary>Whether an action runs.</summary>
    public bool IsRunning => _running is not null;

    /// <summary>The kind of the action running; null when none runs.</summary>
    public ActionKind? RunningKind => _running?.Action.Kind;

    /// <summary>
    /// Starts <paramref name="action"/> and sends its <c>actionStarted</c>; its ID, or null when another runs, when it
    /// is refused with an <c>actionRefused</c>.
    /// </summary>
    public int? Start(AppAction action)
    {
        if (_running is not null)
        {
            log.Info($"The action {action.Kind} was refused, since another runs");
            send(new AppMessage.ActionRefused(action.Kind, ActionRefusal.AnotherRuns));
            return null;
        }

        var running = new Running(++_lastId, action, this);
        _running = running;
        log.Info($"The action {action.Kind} started");
        send(new AppMessage.ActionStarted(running.Id, action.Kind));
        _ = RunAsync(running);
        return running.Id;
    }

    /// <summary>
    /// Cancels the action <paramref name="id"/>, as the window's <c>cancelAction</c> asks. One that has ended, or another's
    /// ID, is ignored.
    /// </summary>
    public void Cancel(int id)
    {
        if (_running is { } running && running.Id == id)
        {
            running.Cancel();
        }
    }

    /// <summary>
    /// The window's connection went: an action that needs the player at the window is cancelled, and one that runs to
    /// its end is left to finish.
    /// </summary>
    public void WindowGone()
    {
        if (_running is { Action.WhenWindowGoes: WhenWindowGoes.Cancel } running)
        {
            running.Cancel();
        }
    }

    /// <summary>
    /// A window connected: it is sent the action running, if one is, with the last progress sent, so that a window
    /// opened while the downloads run shows them. A step still owed is sent when it is due, as to any window.
    /// </summary>
    public void WindowConnected()
    {
        if (_running is not { } running)
        {
            return;
        }

        send(new AppMessage.ActionStarted(running.Id, running.Action.Kind));
        if (running.Sent is { } step)
        {
            send(new AppMessage.ActionProgress(running.Id, step));
        }
    }

    /// <summary>Cancels the action running, as the app stops; any thread.</summary>
    public void Stop() => _running?.Cancel();

    public void Dispose() => _running?.Dispose();

    /// <summary>Runs the action off the dispatcher, and posts its end with its outcome.</summary>
    private async Task RunAsync(Running running)
    {
        // Read once, since the token can't be read once the app has disposed the action as it ends.
        var token = running.Token;
        ActionOutcome outcome;
        try
        {
            outcome = await Task.Run(() => running.Action.Run(running, token), CancellationToken.None);
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException && token.IsCancellationRequested)
        {
            outcome = ActionOutcome.Cancelled;
        }
        catch (Exception e)
        {
            log.Error($"The action {running.Action.Kind} failed", e);
            outcome = ActionOutcome.Failed;
        }

        post(() => End(running, outcome));
    }

    /// <summary>On the dispatcher: the action ended. Progress not yet sent is dropped, since its end says more.</summary>
    private void End(Running running, ActionOutcome outcome)
    {
        _running = null;
        running.Dispose();
        log.Info($"The action {running.Action.Kind} ended: {outcome}");
        send(new AppMessage.ActionEnded(running.Id, running.Action.Kind, outcome));
        Ended?.Invoke(running.Action.Kind, outcome);
    }

    /// <summary>On the dispatcher: sends the action's latest progress, unless it has ended.</summary>
    private void Flush(Running running)
    {
        if (_running == running && running.TakeLatest() is { } step)
        {
            send(new AppMessage.ActionProgress(running.Id, step));
        }
    }

    /// <summary>
    /// An action running: its ID, its cancelling, and its progress, kept as the latest step alone. A step reported is
    /// sent at once when none was sent in the last <see cref="ProgressInterval"/>, and otherwise once that has passed,
    /// with whatever step is latest then.
    /// </summary>
    private sealed class Running(int id, AppAction action, ActionRunner runner) : IProgress<ActionStep>, IDisposable
    {
        private readonly CancellationTokenSource _cancel = new();
        private readonly Lock _gate = new();
        private ActionStep? _latest;
        private ActionStep? _sent;
        private bool _flushOwed;
        private bool _closed;
        private long? _lastSent;
        private ITimer? _timer;

        public int Id => id;

        public AppAction Action => action;

        public CancellationToken Token => _cancel.Token;

        /// <summary>The last step sent; null before the first.</summary>
        public ActionStep? Sent
        {
            get
            {
                lock (_gate)
                {
                    return _sent;
                }
            }
        }

        /// <summary>
        /// Keeps <paramref name="value"/> as the latest step, with a share held between 0 and 1, and one that is no
        /// number dropped, so that every step sent can be written as JSON.
        /// </summary>
        public void Report(ActionStep value)
        {
            if (value is ActionStep.Share { Value: var share })
            {
                if (!double.IsFinite(share))
                {
                    return;
                }

                value = new ActionStep.Share(Math.Clamp(share, 0, 1));
            }

            lock (_gate)
            {
                if (_closed)
                {
                    return;
                }

                _latest = value;
                if (_flushOwed)
                {
                    return;
                }

                _flushOwed = true;
                var wait = _lastSent is { } sent ? ProgressInterval - runner.Time.GetElapsedTime(sent) : TimeSpan.Zero;
                if (wait <= TimeSpan.Zero)
                {
                    runner.Post(() => runner.Flush(this));
                }
                else
                {
                    _timer?.Dispose();
                    _timer = runner.Time.CreateTimer(_ => runner.Post(() => runner.Flush(this)), null, wait, Timeout.InfiniteTimeSpan);
                }
            }
        }

        /// <summary>The step owed to the window, marked sent now; null when none is owed or the action has ended.</summary>
        public ActionStep? TakeLatest()
        {
            lock (_gate)
            {
                if (_closed || !_flushOwed)
                {
                    return null;
                }

                _flushOwed = false;
                _lastSent = runner.Time.GetTimestamp();
                _sent = _latest;
                return _latest;
            }
        }

        public void Cancel()
        {
            try
            {
                _cancel.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // It has ended.
            }
        }

        /// <summary>No more progress is taken or sent.</summary>
        public void Close()
        {
            lock (_gate)
            {
                _closed = true;
                _timer?.Dispose();
                _timer = null;
            }
        }

        public void Dispose()
        {
            Close();
            _cancel.Dispose();
        }
    }

    private TimeProvider Time => time;

    private void Post(Action item) => post(item);
}
