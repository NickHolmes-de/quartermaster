using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Quartermaster.Logging;

namespace Quartermaster.Voice.Native;

/// <summary>
/// A thread of its own with a message-only window that receives <c>WM_INPUT</c> from the keyboard, the game
/// controllers or both, registered with <c>RIDEV_INPUTSINK</c> so that the input arrives while another window, the
/// game's, has the focus (docs/voice-listening.md "Reading the Button"). Raw Input opens no device for exclusive use
/// and installs no hook, so the game sees what it always sees (DATA-21). The mouse is never registered.
/// </summary>
internal sealed class RawInputWindow : IDisposable
{
    private static int s_count;

    private readonly bool _keyboard;
    private readonly bool _controllers;
    private readonly Action<nint> _input;
    private readonly Action _devicesChanged;
    private readonly AppLog _log;
    private readonly ManualResetEventSlim _ready = new();
    private Thread? _thread;
    private nint _window;
    private Exception? _failure;

    // Kept in a field so that the delegate the window class points to is never collected.
    private RawInputMethods.WindowProc? _procedure;

    /// <param name="input">Takes a <c>WM_INPUT</c>'s handle of its data, on the window's thread.</param>
    /// <param name="devicesChanged">Called on the window's thread when a device arrives or goes away.</param>
    public RawInputWindow(bool keyboard, bool controllers, Action<nint> input, Action devicesChanged, AppLog log)
    {
        _keyboard = keyboard;
        _controllers = controllers;
        _input = input;
        _devicesChanged = devicesChanged;
        _log = log;
    }

    /// <summary>Starts the thread and returns once the window is registered for the input.</summary>
    /// <exception cref="Win32Exception">The window can't be created or registered.</exception>
    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "Voice" };
        _thread.Start();
        _ready.Wait();
        if (_failure is { } failure)
        {
            _thread.Join();
            throw failure;
        }
    }

    /// <summary>How long <see cref="Close"/> waits for the window's thread to end.</summary>
    public static readonly TimeSpan EndWait = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Closes the window and waits up to <see cref="EndWait"/> for the thread to end, so that a switch-off or a
    /// shutdown is never held up for longer. True when it ended, and nothing is read once it returns; false when it
    /// is still running, and then its callbacks may still be called.
    /// </summary>
    public bool Close()
    {
        var window = Volatile.Read(ref _window);
        if (window != 0)
        {
            RawInputMethods.PostMessage(window, RawInputMethods.WM_CLOSE, 0, 0);
        }

        var ended = _thread is not { } thread || thread == Thread.CurrentThread || thread.Join(EndWait);
        if (ended)
        {
            _ready.Dispose();
        }

        return ended;
    }

    /// <summary>Closes the window as <see cref="Close"/> does.</summary>
    public void Dispose() => Close();

    private void Run()
    {
        _procedure = WindowProcedure;
        var instance = RawInputMethods.GetModuleHandle(null);
        var className = Marshal.StringToHGlobalUni($"Quartermaster.Voice.{Interlocked.Increment(ref s_count)}");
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
            var window = RawInputMethods.CreateWindow(0, className, "Quartermaster voice", 0, 0, 0, 0, 0, RawInputMethods.HWND_MESSAGE, 0, instance, 0);
            if (window == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            if (!Register(window, remove: false))
            {
                var error = Marshal.GetLastPInvokeError();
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

    private bool Register(nint window, bool remove)
    {
        var flags = remove ? RawInputMethods.RIDEV_REMOVE : RawInputMethods.RIDEV_INPUTSINK | RawInputMethods.RIDEV_DEVNOTIFY;
        var target = remove ? 0 : window;
        var devices = new List<RawInputMethods.RawInputDevice>();
        if (_keyboard)
        {
            devices.Add(new() { UsagePage = RawInputMethods.UsagePageGeneric, Usage = RawInputMethods.UsageKeyboard, Flags = flags, Target = target });
        }

        if (_controllers)
        {
            devices.Add(new() { UsagePage = RawInputMethods.UsagePageGeneric, Usage = RawInputMethods.UsageJoystick, Flags = flags, Target = target });
            devices.Add(new() { UsagePage = RawInputMethods.UsagePageGeneric, Usage = RawInputMethods.UsageGamepad, Flags = flags, Target = target });
        }

        return RawInputMethods.RegisterRawInputDevices([.. devices], (uint)devices.Count, (uint)Unsafe.SizeOf<RawInputMethods.RawInputDevice>());
    }

    private nint WindowProcedure(nint window, uint message, nuint wParam, nint lParam)
    {
        // An exception must never cross into Windows.
        try
        {
            switch (message)
            {
                case RawInputMethods.WM_INPUT:
                    _input(lParam);

                    // DefWindowProc frees the input's data.
                    return RawInputMethods.DefWindowProc(window, message, wParam, lParam);
                case RawInputMethods.WM_INPUT_DEVICE_CHANGE:
                    _devicesChanged();
                    return 0;
                case RawInputMethods.WM_CLOSE:
                    Register(window, remove: true);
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
            _log.Error("Reading the push-to-talk buttons failed", e);
            return 0;
        }
    }
}
