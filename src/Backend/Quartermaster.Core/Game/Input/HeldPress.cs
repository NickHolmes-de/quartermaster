using Quartermaster.Game.Bindings;

namespace Quartermaster.Game.Input;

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
