using System.Runtime.InteropServices;
using System.Threading.Channels;
using Quartermaster.Game.Bindings;
using Quartermaster.Logging;

namespace Quartermaster.Game.Input;

/// <summary>
/// The one queue every game action goes through, in the order of the presses, with its waits off the
/// dispatcher (docs/bindings.md "Sending"). An action the game's telemetry service takes now is run through
/// it; any other is sent as scan codes (ADR 0003). Any thread may add to it.
/// </summary>
public sealed class InputQueue
{
    private readonly Channel<Func<CancellationToken, Task>> _items =
        Channel.CreateUnbounded<Func<CancellationToken, Task>>(new UnboundedChannelOptions { SingleReader = true });

    private readonly IGameKeyboard _keyboard;
    private readonly Func<ActionBindings> _bindings;
    private readonly IActionService? _service;
    private readonly Func<TimeSpan, CancellationToken, Task> _wait;
    private readonly Action<Action> _post;
    private readonly Action<ActionId, DateTimeOffset> _sent;
    private readonly TimeProvider _time;
    private readonly AppLog _log;

    // The holds whose keys are down, until their release is sent; read and changed only by the queue's loop.
    private readonly List<HeldPress> _holding = [];

    // The key ups a letting go sends, reused; read and changed only by the queue's loop.
    private readonly List<InputStep> _ups = [];

    /// <param name="bindings">The bindings at each press: <see cref="BindingStore.Current"/>.</param>
    /// <param name="service">The game's telemetry service, <c>TelemetryActions</c>; null to send every action as scan codes.</param>
    /// <param name="wait">Waits for the time given: <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.</param>
    /// <param name="post">Runs a result on the dispatcher: <c>Dispatcher.Post</c>.</param>
    /// <param name="sent">Takes each action sent, with the time it was sent, on the dispatcher: <c>AssumedState.ActionSent</c>.</param>
    public InputQueue(
        IGameKeyboard keyboard,
        Func<ActionBindings> bindings,
        IActionService? service,
        Func<TimeSpan, CancellationToken, Task> wait,
        Action<Action> post,
        Action<ActionId, DateTimeOffset> sent,
        TimeProvider time,
        AppLog log)
    {
        _keyboard = keyboard;
        _bindings = bindings;
        _service = service;
        _wait = wait;
        _post = post;
        _sent = sent;
        _time = time;
        _log = log;
    }

    /// <summary>
    /// Queues a tap, a double-tap or a hold for a set time of the action. <paramref name="done"/> is called on
    /// the dispatcher, with false when the press was not sent, so that the caller can tell the player.
    /// </summary>
    /// <exception cref="ArgumentException">The press is a hold, which <see cref="Hold"/> sends.</exception>
    public void Send(ActionId action, Press press, Action<bool> done)
    {
        ArgumentNullException.ThrowIfNull(done);
        Send(action, press, (SendOutcome outcome) => done(outcome == SendOutcome.Sent));
    }

    /// <summary>
    /// Queues a tap, a double-tap or a hold for a set time of the action. <paramref name="done"/> is called on
    /// the dispatcher with whether it was sent, or why not, so that the caller can tell the player which.
    /// </summary>
    /// <exception cref="ArgumentException">The press is a hold, which <see cref="Hold"/> sends.</exception>
    public void Send(ActionId action, Press press, Action<SendOutcome> done)
    {
        if (press is Quartermaster.Game.Input.Hold)
        {
            throw new ArgumentException("A hold is sent with Hold, and ends with its Release.", nameof(press));
        }

        _items.Writer.TryWrite(cancellationToken => SendAsync(action, press, done, cancellationToken));
    }

    /// <summary>
    /// Queues the action's key down, and gives the press whose <see cref="HeldPress.Release"/> queues its up.
    /// <paramref name="done"/> is called on the dispatcher once the down is sent or has failed; for an action
    /// the telemetry service holds, once the release has run it, since the service takes a hold only with its
    /// length.
    /// </summary>
    public HeldPress Hold(ActionId action, Action<bool> done)
    {
        var held = new HeldPress(this, action);
        _items.Writer.TryWrite(cancellationToken => DownAsync(held, done, cancellationToken));
        return held;
    }

    /// <summary>
    /// Sends the queued presses one at a time until <see cref="Complete"/> or the cancellation. A press that
    /// throws is logged, and the queue goes on. At the cancellation, the press being sent lets go of its keys, and
    /// so does each hold whose release had not been sent, so that no key is left down when the app ends.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var item in _items.Reader.ReadAllAsync(cancellationToken))
            {
                try
                {
                    await item(cancellationToken);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    _log.Error("A press failed", e);
                }
            }
        }
        finally
        {
            foreach (var held in _holding)
            {
                LetGo(held.Action, held.Down);
            }

            _holding.Clear();
        }
    }

    /// <summary>Ends the queue once the presses already queued are sent.</summary>
    public void Complete() => _items.Writer.TryComplete();

    internal void Release(HeldPress held) =>
        _items.Writer.TryWrite(cancellationToken => UpAsync(held, cancellationToken));

    /// <summary>
    /// Sends the press: through the telemetry service when it takes the action, once whatever the press type,
    /// with the hold time of a hold for a set time for an action that can be held; else as scan codes.
    /// </summary>
    private async Task SendAsync(ActionId action, Press press, Action<SendOutcome> done, CancellationToken cancellationToken)
    {
        if (_service?.Find(action.Name) is { } served)
        {
            var hold = served.Holdable && press is HoldFor(var time) ? time : (TimeSpan?)null;
            Finish(action, await TriggerAsync(action, hold, cancellationToken) ? SendOutcome.Sent : SendOutcome.Refused, done);
            return;
        }

        var (key, unsendable) = Resolve(action);
        var down = new List<ScanCode>();
        var outcome = key is null ? unsendable : await RunAsync(action, InputSequence.For(key, press), down, cancellationToken);
        Finish(action, outcome, done);
    }

    /// <summary>
    /// Sends a hold's down. Through the telemetry service, an action that can't be held is run now and its
    /// release does nothing; one that can is run at the release, with the time it was held.
    /// </summary>
    private async Task DownAsync(HeldPress held, Action<bool> done, CancellationToken cancellationToken)
    {
        if (_service?.Find(held.Action.Name) is { } served)
        {
            if (served.Holdable)
            {
                held.ServiceHold = (_time.GetTimestamp(), done);
                return;
            }

            Finish(held.Action, await TriggerAsync(held.Action, null, cancellationToken), done);
            return;
        }

        var (key, _) = Resolve(held.Action);
        var sent = key is not null && await RunAsync(held.Action, InputSequence.Down(key), held.Down, cancellationToken) == SendOutcome.Sent;
        if (sent)
        {
            _holding.Add(held);
        }

        Finish(held.Action, sent, done);
    }

    /// <summary>
    /// Lets go of the keys the held press put down, and only those; or runs the hold the telemetry service
    /// holds, for the time since its down.
    /// </summary>
    private async Task UpAsync(HeldPress held, CancellationToken cancellationToken)
    {
        if (held.ServiceHold is { } hold)
        {
            held.ServiceHold = null;
            Finish(held.Action, await TriggerAsync(held.Action, _time.GetElapsedTime(hold.Since), cancellationToken), hold.Done);
            return;
        }

        _holding.Remove(held);
        LetGo(held.Action, held.Down);
    }

    /// <summary>
    /// Runs the action through the telemetry service; true when the game took it (docs/telemetry.md "Actions").
    /// An action the game refused, or a call that failed, is logged and not sent again as scan codes, so that
    /// one press never acts twice (ADR 0003).
    /// </summary>
    private async Task<bool> TriggerAsync(ActionId action, TimeSpan? hold, CancellationToken cancellationToken)
    {
        try
        {
            var answer = await _service!.TriggerAsync(action.Name, hold, cancellationToken);
            if (!answer.Taken)
            {
                _log.Warning($"{action.ActionMap}/{action.Name} was not taken by the game: it answered {answer.Name}");
                return false;
            }

            if (_log.DebugEnabled)
            {
                _log.Debug($"Sent {action.ActionMap}/{action.Name} through the telemetry service{(hold is { } time ? $", held {time.TotalMilliseconds:0} ms" : "")}: {answer.Name}");
            }

            return true;
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            NotSent(action, $"the telemetry service failed: {AppLog.Describe(e)}");
            return false;
        }
    }

    private void Finish(ActionId action, bool sent, Action<bool> done) =>
        Finish(action, sent ? SendOutcome.Sent : SendOutcome.Refused, (SendOutcome outcome) => done(outcome == SendOutcome.Sent));

    private void Finish(ActionId action, SendOutcome outcome, Action<SendOutcome> done)
    {
        if (outcome == SendOutcome.Sent)
        {
            var sentAt = _time.GetUtcNow();
            _post(() =>
            {
                _sent(action, sentAt);
                done(outcome);
            });
        }
        else
        {
            _post(() => done(outcome));
        }
    }

    /// <summary>
    /// The action's key as scan codes, from the bindings now; or null, logged, with why it can't be sent.
    /// </summary>
    private (SendableKey? Key, SendOutcome Unsendable) Resolve(ActionId action)
    {
        var bound = _bindings().Find(action.ActionMap, action.Name);
        var (failure, outcome) = bound switch
        {
            null => ("it is not in the actions table", SendOutcome.NotInTable),
            { Binding: null } => ("it has no keyboard binding", SendOutcome.NotBound),
            _ => ((string?)null, SendOutcome.Sent),
        };
        if (failure is null && ScanCodes.Of(bound!.Binding!) is { } key)
        {
            return (key, SendOutcome.Sent);
        }

        NotSent(action, failure ?? $"its key, {bound!.Binding!.Key}, has no scan code");
        return (null, failure is null ? SendOutcome.NoScanCode : outcome);
    }

    /// <summary>
    /// Sends the steps, the key steps between two waits at once. Before each that puts a key down, it checks that
    /// the game has the focus; a key step of ups only is always sent, so that no key stays down. A step that
    /// can't be sent ends the press: the keys it put down are let go, and the result is false.
    /// </summary>
    /// <param name="down">The keys down, in the order they went down, kept up to date.</param>
    private async Task<SendOutcome> RunAsync(ActionId action, IReadOnlyList<InputStep> steps, List<ScanCode> down, CancellationToken cancellationToken)
    {
        var sent = false;
        try
        {
            var batch = new List<InputStep>();
            foreach (var step in steps)
            {
                if (step.Kind != InputStepKind.Wait)
                {
                    batch.Add(step);
                    continue;
                }

                if (SendBatch(action, batch, down) is var outcome && outcome != SendOutcome.Sent)
                {
                    return outcome;
                }

                await _wait(step.Wait, cancellationToken);
            }

            var last = SendBatch(action, batch, down);
            sent = last == SendOutcome.Sent;
            if (sent && _log.DebugEnabled)
            {
                _log.Debug($"Sent {action.ActionMap}/{action.Name}: {string.Join(", ", steps)}");
            }

            return last;
        }
        finally
        {
            // A wait that was cancelled, when the app stops, lets go too.
            if (!sent)
            {
                LetGo(action, down);
            }
        }
    }

    private SendOutcome SendBatch(ActionId action, List<InputStep> batch, List<ScanCode> down)
    {
        if (batch.Count == 0)
        {
            return SendOutcome.Sent;
        }

        try
        {
            if (batch.Exists(step => step.Kind == InputStepKind.Down) && !_keyboard.GameHasFocus())
            {
                NotSent(action, "the game does not have the focus");
                return SendOutcome.NoFocus;
            }

            if (!_keyboard.Send(CollectionsMarshal.AsSpan(batch)))
            {
                NotSent(action, "Windows refused the input");
                return SendOutcome.Refused;
            }

            foreach (var step in batch)
            {
                if (step.Kind == InputStepKind.Down)
                {
                    down.Add(step.Key);
                }
                else
                {
                    down.Remove(step.Key);
                }
            }

            return SendOutcome.Sent;
        }
        finally
        {
            batch.Clear();
        }
    }

    /// <summary>Lets go of the keys down, the last one first, whatever has the focus.</summary>
    private void LetGo(ActionId action, List<ScanCode> down)
    {
        if (down.Count == 0)
        {
            return;
        }

        _ups.Clear();
        for (var i = down.Count - 1; i >= 0; i--)
        {
            _ups.Add(InputStep.KeyUp(down[i]));
        }

        var sent = _keyboard.Send(CollectionsMarshal.AsSpan(_ups));
        _ups.Clear();
        if (sent)
        {
            down.Clear();
        }
        else
        {
            _log.Warning($"The keys of {action.ActionMap}/{action.Name} can't be let go: Windows refused the input");
        }
    }

    private void NotSent(ActionId action, string reason) =>
        _log.Warning($"{action.ActionMap}/{action.Name} was not sent: {reason}");
}

/// <summary>
/// A press of type hold whose key is down, from <see cref="InputQueue.Hold"/> until its <see cref="Release"/>.
/// </summary>
public sealed class HeldPress
{
    private readonly InputQueue _queue;
    private bool _released;

    internal HeldPress(InputQueue queue, ActionId action)
    {
        _queue = queue;
        Action = action;
    }

    public ActionId Action { get; }

    /// <summary>The keys its down put down, read and changed only by the queue.</summary>
    internal List<ScanCode> Down { get; } = [];

    /// <summary>
    /// For an action the telemetry service holds: the timestamp of its down, and the callback its release
    /// answers; read and changed only by the queue.
    /// </summary>
    internal (long Since, Action<bool> Done)? ServiceHold { get; set; }

    /// <summary>Queues the key's up. A second release does nothing.</summary>
    public void Release()
    {
        if (!_released)
        {
            _released = true;
            _queue.Release(this);
        }
    }
}
