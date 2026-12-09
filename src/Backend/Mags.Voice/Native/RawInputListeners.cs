namespace Mags.Voice.Native;

/// <summary>
/// The listeners of the process's one Raw Input reader, and the devices they need together
/// (docs/voice-listening.md "Reading the Button"). A listener is called only while it has not left, under its own lock,
/// which its leaving waits for, so that once its leaving returns it is called no more and may free what its calls read,
/// and so that one listener's slow call holds up no other's leaving.
/// </summary>
internal sealed class RawInputListeners
{
    private readonly Lock _gate = new();

    // Replaced, never changed in place, so that a call reads the list without the gate.
    private RawInputListener[] _listeners = [];

    /// <summary>The devices the listeners that have not left read, together.</summary>
    public RawInputDevices Needs
    {
        get
        {
            var needs = RawInputDevices.None;
            foreach (var listener in Volatile.Read(ref _listeners))
            {
                needs |= listener.Left ? RawInputDevices.None : listener.Devices;
            }

            return needs;
        }
    }

    public void Add(RawInputListener listener)
    {
        lock (_gate)
        {
            Volatile.Write(ref _listeners, [.. _listeners, listener]);
        }
    }

    /// <summary>
    /// Takes <paramref name="listener"/> out, and waits up to <paramref name="wait"/> for a call to it in progress to
    /// end. True when none is running once this returns.
    /// </summary>
    public bool Remove(RawInputListener listener, TimeSpan wait)
    {
        listener.MarkLeft();
        lock (_gate)
        {
            Volatile.Write(ref _listeners, [.. _listeners.Where(l => l != listener)]);
        }

        // The listener's lock is re-entrant, so that a listener may leave from its own call.
        if (!listener.Calls.TryEnter(wait))
        {
            return false;
        }

        listener.Calls.Exit();
        return true;
    }

    /// <summary>Hands a <c>WM_INPUT</c>'s handle to each listener that reads its device and has not left.</summary>
    public void Input(RawInputDevices device, nint rawInput)
    {
        foreach (var listener in Volatile.Read(ref _listeners))
        {
            if ((listener.Devices & device) == 0)
            {
                continue;
            }

            lock (listener.Calls)
            {
                if (!listener.Left)
                {
                    listener.Input(rawInput);
                }
            }
        }
    }

    /// <summary>Tells each listener that has not left that a device arrived or went away.</summary>
    public void DevicesChanged()
    {
        foreach (var listener in Volatile.Read(ref _listeners))
        {
            lock (listener.Calls)
            {
                if (!listener.Left)
                {
                    listener.DevicesChanged();
                }
            }
        }
    }
}
