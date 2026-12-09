using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Mags.Logging;

namespace Mags.Voice.Native;

/// <summary>
/// The <see cref="RawInputReader"/>'s thread, with a message-only window that receives <c>WM_INPUT</c> from what its
/// listeners read, the keyboard, the game controllers or both, registered with <c>RIDEV_INPUTSINK</c> so that the
/// input arrives while another window, the game's, has the focus (docs/voice-listening.md "Reading the Button"). Raw
/// Input opens no device for exclusive use and installs no hook, so the game sees what it always sees (DATA-21). The
/// mouse is never registered.
/// </summary>
internal sealed class RawInputWindow(RawInputListeners listeners, AppLog log) : IRawInputThread, IDisposable
{
    /// <summary>Asks the window to register for the devices its <c>wParam</c> holds; it answers 0, or the error's code.</summary>
    private const uint RegisterMessage = RawInputMethods.WM_APP + 1;

    /// <summary>
    /// Asks the window to register for what the listeners need now. It is posted, so that no caller sees its failure,
    /// which is logged.
    /// </summary>
    private const uint ChangedMessage = RawInputMethods.WM_APP + 2;

    /// <summary>How long <see cref="Register"/> waits for the window's answer, in milliseconds.</summary>
    private const uint RegisterWait = 2000;

    private static int s_count;

    private readonly ManualResetEventSlim _ready = new();
    private Thread? _thread;
    private nint _window;
    private Exception? _failure;

    // The devices the window registers as it starts; set before its thread starts.
    private RawInputDevices _startNeeds;

    // The devices registered now; used on the window's thread alone.
    private RawInputDevices _registered;

    // Kept in a field so that the delegate the window class points to is never collected.
    private RawInputMethods.WindowProc? _procedure;

    /// <inheritdoc/>
    public bool Running => Volatile.Read(ref _window) != 0;

    /// <inheritdoc/>
    public void Start(RawInputDevices needs)
    {
        _startNeeds = needs;
        _thread = new Thread(Run) { IsBackground = true, Name = "Raw Input" };
        _thread.Start();
        _ready.Wait();
        if (_failure is { } failure)
        {
            _thread.Join();
            throw failure;
        }
    }

    /// <inheritdoc/>
    public void Register(RawInputDevices needs)
    {
        var window = Volatile.Read(ref _window);
        if (window == 0)
        {
            throw new Win32Exception(RawInputMethods.ERROR_INVALID_WINDOW_HANDLE);
        }

        if (RawInputMethods.SendMessageTimeout(window, RegisterMessage, (nuint)needs, 0, RawInputMethods.SMTO_ABORTIFHUNG, RegisterWait, out var error) == 0)
        {
            // No error is set when the wait ran out.
            throw new Win32Exception(Marshal.GetLastPInvokeError() is var failed and not 0 ? failed : RawInputMethods.ERROR_TIMEOUT);
        }

        if (error != 0)
        {
            throw new Win32Exception((int)error);
        }
    }

    /// <inheritdoc/>
    public void Changed()
    {
        var window = Volatile.Read(ref _window);
        if (window != 0 && !RawInputMethods.PostMessage(window, ChangedMessage, 0, 0))
        {
            log.Warning($"A change of what Raw Input reads could not be posted: error {Marshal.GetLastPInvokeError()}");
        }
    }

    /// <inheritdoc/>
    public bool Close()
    {
        var window = Volatile.Read(ref _window);
        if (window != 0)
        {
            RawInputMethods.PostMessage(window, RawInputMethods.WM_CLOSE, 0, 0);
        }

        var ended = _thread is not { } thread || thread == Thread.CurrentThread || thread.Join(RawInputReader.EndWait);
        if (ended)
        {
            _ready.Dispose();
        }
        else
        {
            log.Warning("The Raw Input reader did not end in time, and is left to end on its own");
        }

        return ended;
    }

    /// <summary>Ends the thread as <see cref="Close"/> does.</summary>
    public void Dispose() => Close();

    private void Run()
    {
        _procedure = WindowProcedure;
        var instance = RawInputMethods.GetModuleHandle(null);
        var className = Marshal.StringToHGlobalUni($"Mags.RawInput.{Interlocked.Increment(ref s_count)}");
        var registered = false;
        try
        {
            var windowClass = new RawInputMethods.WindowClass
            {
                Size = (uint)Unsafe.SizeOf<RawInputMethods.WindowClass>(),
                Procedure = Marshal.GetFunctionPointerForDelegate(_procedure),
                Instance = instance,
                ClassName = className,
            };
            if (RawInputMethods.RegisterClass(in windowClass) == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            registered = true;
            var window = RawInputMethods.CreateWindow(0, className, "Mags Raw Input", 0, 0, 0, 0, 0, RawInputMethods.HWND_MESSAGE, 0, instance, 0);
            if (window == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            if (Register(window, _startNeeds) is var error and not 0)
            {
                RawInputMethods.DestroyWindow(window);
                throw new Win32Exception(error);
            }

            Volatile.Write(ref _window, window);
        }
        catch (Win32Exception e)
        {
            _failure = e;
            _ready.Set();
            if (registered)
            {
                RawInputMethods.UnregisterClass(className, instance);
            }

            Marshal.FreeHGlobal(className);
            return;
        }

        _ready.Set();
        try
        {
            while (RawInputMethods.GetMessage(out var message, 0, 0, 0) > 0)
            {
                RawInputMethods.DispatchMessage(in message);
            }
        }
        finally
        {
            Volatile.Write(ref _window, 0);
            RawInputMethods.UnregisterClass(className, instance);
            Marshal.FreeHGlobal(className);
        }
    }

    /// <summary>
    /// On the window's thread: registers the devices in <paramref name="needs"/> not yet registered, and lets go of those
    /// not in it. 0 when done, or the error's code, and then what was registered stays as it was.
    /// </summary>
    private int Register(nint window, RawInputDevices needs)
    {
        var added = needs & ~_registered;
        var removed = _registered & ~needs;
        var devices = new List<RawInputMethods.RawInputDevice>();
        Add(devices, added, RawInputMethods.RIDEV_INPUTSINK | RawInputMethods.RIDEV_DEVNOTIFY, window);
        Add(devices, removed, RawInputMethods.RIDEV_REMOVE, 0);
        if (devices.Count == 0)
        {
            return 0;
        }

        if (!RawInputMethods.RegisterRawInputDevices([.. devices], (uint)devices.Count, (uint)Unsafe.SizeOf<RawInputMethods.RawInputDevice>()))
        {
            return Marshal.GetLastPInvokeError();
        }

        _registered = needs;
        return 0;
    }

    private static void Add(List<RawInputMethods.RawInputDevice> devices, RawInputDevices which, uint flags, nint target)
    {
        if ((which & RawInputDevices.Keyboard) != 0)
        {
            devices.Add(new() { UsagePage = RawInputMethods.UsagePageGeneric, Usage = RawInputMethods.UsageKeyboard, Flags = flags, Target = target });
        }

        if ((which & RawInputDevices.Controllers) != 0)
        {
            devices.Add(new() { UsagePage = RawInputMethods.UsagePageGeneric, Usage = RawInputMethods.UsageJoystick, Flags = flags, Target = target });
            devices.Add(new() { UsagePage = RawInputMethods.UsagePageGeneric, Usage = RawInputMethods.UsageGamepad, Flags = flags, Target = target });
        }
    }

    private nint WindowProcedure(nint window, uint message, nuint wParam, nint lParam)
    {
        // An exception must never cross into Windows.
        try
        {
            switch (message)
            {
                case RawInputMethods.WM_INPUT:
                    // Only the header is read here, for the input's kind; each listener reads what is its own.
                    switch (RawInputData.Header(lParam))
                    {
                        case (RawInputMethods.RIM_TYPEKEYBOARD, _):
                            listeners.Input(RawInputDevices.Keyboard, lParam);
                            break;
                        case (RawInputMethods.RIM_TYPEHID, _):
                            listeners.Input(RawInputDevices.Controllers, lParam);
                            break;
                    }

                    // DefWindowProc frees the input's data.
                    return RawInputMethods.DefWindowProc(window, message, wParam, lParam);
                case RawInputMethods.WM_INPUT_DEVICE_CHANGE:
                    listeners.DevicesChanged();
                    return 0;
                case RegisterMessage:
                    return Register(window, (RawInputDevices)wParam);
                case ChangedMessage:
                    if (Register(window, listeners.Needs) is var error and not 0)
                    {
                        log.Warning($"Raw Input could not be registered for what its listeners read: error {error}");
                    }

                    return 0;
                case RawInputMethods.WM_CLOSE:
                    Register(window, RawInputDevices.None);
                    RawInputMethods.DestroyWindow(window);
                    return 0;
                case RawInputMethods.WM_DESTROY:
                    RawInputMethods.PostQuitMessage(0);
                    return 0;
                default:
                    return RawInputMethods.DefWindowProc(window, message, wParam, lParam);
            }
        }
        catch (Exception e)
        {
            log.Error("Reading Raw Input failed", e);
            return 0;
        }
    }
}
