using Mags.Logging;

namespace Mags.Voice.Native;

/// <summary>
/// The process's one Raw Input reader, which every reader of a device listens through (docs/voice-listening.md
/// "Reading the Button"). Windows gives a device's Raw Input to one window per process, the last registered, so two
/// readers would take it from each other. The first listener starts its thread, which then runs until the reader is
/// disposed; the devices registered are those the listeners need together, and none once the last has left. It keeps
/// nothing of an input: each listener reads what is its own and drops the rest (DATA-21).
/// </summary>
public sealed class RawInputReader : IDisposable
{
    /// <summary>How long a listener's leaving waits for a call in progress, and the reader's end for its thread.</summary>
    public static readonly TimeSpan EndWait = TimeSpan.FromSeconds(1);

    private readonly Lock _gate = new();
    private readonly RawInputListeners _listeners = new();
    private readonly Func<RawInputListeners, IRawInputThread> _newThread;
    private IRawInputThread? _thread;
    private bool _disposed;

    public RawInputReader(AppLog log)
        : this(listeners => new RawInputWindow(listeners, log))
    {
    }

    internal RawInputReader(Func<RawInputListeners, IRawInputThread> newThread) => _newThread = newThread;

    /// <summary>
    /// Starts reading <paramref name="devices"/> for a listener: <paramref name="input"/> takes each <c>WM_INPUT</c>'s
    /// handle of a device it reads, and <paramref name="devicesChanged"/> is called when a device arrives or goes away,
    /// both on the reader's thread. Returns once the devices are registered.
    /// </summary>
    /// <exception cref="System.ComponentModel.Win32Exception">The thread's window can't be created, or the devices registered.</exception>
    public RawInputListener Listen(RawInputDevices devices, Action<nint> input, Action devicesChanged)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(devicesChanged);
        var listener = new RawInputListener(this, devices, input, devicesChanged);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            // The devices are registered before the listener is added, so that one whose start fails was never called,
            // and its caller may free what its calls would have read.
            var needs = _listeners.Needs | devices;
            var thread = _thread;
            if (thread is { Running: true })
            {
                try
                {
                    thread.Register(needs);
                }
                catch
                {
                    // A request whose wait ran out is still carried out, so that a change is posted behind it, which
                    // lets go of the devices no listener reads.
                    thread.Changed();
                    throw;
                }
            }
            else
            {
                // A thread that failed to start, or ended on its own, has ended, so that the next listener starts one
                // afresh.
                thread?.Close();
                thread = _newThread(_listeners);
                thread.Start(needs);
                Volatile.Write(ref _thread, thread);
            }

            _listeners.Add(listener);

            // A change posted by a listener leaving while this one was registered may have let its devices go.
            thread.Changed();
        }

        return listener;
    }

    /// <summary>
    /// Starts reading the keyboard for a listener of keys alone, such as the overlay's hotkey (docs/app.md "The
    /// Overlay's Hotkey"): <paramref name="key"/> takes each key's scan code, its <c>E0</c> flag and whether it went
    /// down, on the reader's thread, and must drop at once a key not its own. The bytes Raw Input gave are cleared once
    /// it returns (DATA-21). Returns once the keyboard is registered.
    /// </summary>
    /// <exception cref="System.ComponentModel.Win32Exception">The thread's window can't be created, or the keyboard registered.</exception>
    public RawInputListener ListenToKeys(Action<ushort, bool, bool> key)
    {
        ArgumentNullException.ThrowIfNull(key);

        // Holds no controller's data, so that it has nothing to free.
        var data = new RawInputData();

        void Input(nint rawInput)
        {
            try
            {
                if (RawInputData.Header(rawInput) is (RawInputMethods.RIM_TYPEKEYBOARD, _)
                    && data.Read(rawInput)
                    && data.Key() is var (scanCode, extended, down))
                {
                    key(scanCode, extended, down);
                }
            }
            finally
            {
                data.Forget();
            }
        }

        return Listen(RawInputDevices.Keyboard, Input, static () => { });
    }

    /// <summary>Takes the listener out, and lets go of the devices no other listener reads.</summary>
    internal bool Leave(RawInputListener listener)
    {
        var ended = _listeners.Remove(listener, EndWait);

        // Posted without the gate, so that a listener leaving from its own call never waits for a listener starting,
        // which waits for the thread.
        Volatile.Read(ref _thread)?.Changed();
        return ended;
    }

    /// <summary>Ends the reader's thread, waiting up to <see cref="EndWait"/> for it.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _thread?.Close();
            Volatile.Write(ref _thread, null);
        }
    }
}

/// <summary>The reader's thread with its window, which registers what the listeners need.</summary>
internal interface IRawInputThread
{
    /// <summary>Whether the thread runs, which it stops doing only when closed or when its message loop ends on its own.</summary>
    bool Running { get; }

    /// <summary>Starts the thread and returns once it is registered for <paramref name="needs"/>.</summary>
    /// <exception cref="System.ComponentModel.Win32Exception">The window can't be created or registered.</exception>
    void Start(RawInputDevices needs);

    /// <summary>Registers, on the thread, for <paramref name="needs"/>, and waits for it.</summary>
    /// <exception cref="System.ComponentModel.Win32Exception">The devices can't be registered, or the thread did not answer.</exception>
    void Register(RawInputDevices needs);

    /// <summary>Asks the thread to register for what the listeners need now, without waiting.</summary>
    void Changed();

    /// <summary>Ends the thread, waiting up to <see cref="RawInputReader.EndWait"/>; true when it ended.</summary>
    bool Close();
}
