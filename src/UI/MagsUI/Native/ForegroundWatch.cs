using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MagsUI.Overlay;

namespace MagsUI.Native;

/// <summary>
/// What the watch keeps of the foreground window (GAME-23): whether it is the game's or one of the overlay's own, and
/// the game's monitor while the game's is in front.
/// </summary>
/// <param name="Game">Whether the foreground window is the game's.</param>
/// <param name="Overlay">Whether the foreground window is one of the overlay's own.</param>
/// <param name="GameMonitor">The game's window's monitor, while it is the foreground window; else null.</param>
internal readonly record struct FrontWindow(bool Game, bool Overlay, nint? GameMonitor)
{
    /// <summary>Whether the foreground window is the game's or one of the overlay's own.</summary>
    public bool GameOrOverlay => Game || Overlay;
}

/// <summary>
/// Watches which window is in front (docs/overlay.md "Being in Front"), only through <c>SetWinEventHook</c> for
/// <c>EVENT_SYSTEM_FOREGROUND</c> with <c>WINEVENT_OUTOFCONTEXT</c>, which loads nothing into any process, and
/// <c>GetForegroundWindow</c> (GAME-23). Of the foreground window it reads only its process ID and, for the game's, its
/// monitor, and logs nothing of it. It opens no process (GAME-14). Made, used and disposed on the UI thread, whose
/// message loop the hook's events come through; one at a time.
/// </summary>
internal sealed partial class ForegroundWatch : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

    // The one watch running, which the static callback the hook calls hands each event to.
    private static ForegroundWatch? s_current;

    private readonly int _gameProcess;
    private readonly Func<nint, bool> _isOverlayWindow;
    private readonly Action<FrontWindow> _changed;
    private nint _hook;

    /// <param name="gameProcess">The game's process ID, as the background app sent it.</param>
    /// <param name="isOverlayWindow">Whether a window is one of the overlay's own.</param>
    /// <param name="changed">Called on the UI thread with what the watch keeps at each change of the foreground window.</param>
    private ForegroundWatch(int gameProcess, Func<nint, bool> isOverlayWindow, Action<FrontWindow> changed)
    {
        _gameProcess = gameProcess;
        _isOverlayWindow = isOverlayWindow;
        _changed = changed;
    }

    /// <summary>
    /// Starts watching for <paramref name="gameProcess"/>'s window, disposing any watch running, and returns what is in
    /// front now, with the watch; the watch is null when the hook could not be set, and the front then is read once.
    /// </summary>
    public static unsafe (ForegroundWatch? Watch, FrontWindow Now) Start(int gameProcess, Func<nint, bool> isOverlayWindow, Action<FrontWindow> changed)
    {
        s_current?.Dispose();
        var watch = new ForegroundWatch(gameProcess, isOverlayWindow, changed);
        watch._hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, &OnEvent, 0, 0, WINEVENT_OUTOFCONTEXT);
        var now = watch.Front(GetForegroundWindow());
        if (watch._hook == 0)
        {
            return (null, now);
        }

        s_current = watch;
        return (watch, now);
    }

    public void Dispose()
    {
        if (_hook != 0)
        {
            UnhookWinEvent(_hook);
            _hook = 0;
        }

        if (ReferenceEquals(s_current, this))
        {
            s_current = null;
        }
    }

    /// <summary>What the watch keeps of <paramref name="window"/>: whether it is the game's or the overlay's, and the game's monitor.</summary>
    private FrontWindow Front(nint window)
    {
        if (window == 0)
        {
            return new FrontWindow(Game: false, Overlay: false, null);
        }

        if (_isOverlayWindow(window))
        {
            return new FrontWindow(Game: false, Overlay: true, null);
        }

        _ = GetWindowThreadProcessId(window, out var process);
        return process == (uint)_gameProcess
            ? new FrontWindow(Game: true, Overlay: false, MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST))
            : new FrontWindow(Game: false, Overlay: false, null);
    }

    /// <summary>The foreground window's handle, kept as the interactive mode opens to be made the foreground again as it closes.</summary>
    public static nint Foreground() => GetForegroundWindow();

    /// <summary>
    /// Makes <paramref name="window"/>, kept as the interactive mode opened, the foreground window again, if it still
    /// exists (GAME-24); whether Windows did.
    /// </summary>
    public static bool BringBack(nint window) =>
        window != 0 && NativeMethods.IsWindow(window) && NativeMethods.SetForegroundWindow(window);

    /// <summary>
    /// The whole of <paramref name="monitor"/>, in physical pixels, which the interactive mode's backdrop covers; null
    /// when Windows can't say.
    /// </summary>
    public static PixelArea? MonitorArea(nint monitor)
    {
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            return null;
        }

        var area = info.Monitor;
        return new PixelArea(area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top);
    }

    /// <summary>
    /// The work area of <paramref name="monitor"/>, in physical pixels: its left, top, width and height; null when
    /// Windows can't say, as for a monitor just unplugged.
    /// </summary>
    public static PixelArea? WorkArea(nint monitor)
    {
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            return null;
        }

        var work = info.Work;
        return new PixelArea(work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnEvent(nint hook, uint winEvent, nint window, int objectId, int childId, uint thread, uint time)
    {
        try
        {
            if (s_current is { } watch && watch._hook == hook)
            {
                watch._changed(watch.Front(window));
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // An exception may not cross back into Windows; the next event reads the front again.
        }
    }

    [LibraryImport("user32.dll")]
    private static unsafe partial nint SetWinEventHook(
        uint eventMin,
        uint eventMax,
        nint module,
        delegate* unmanaged[Stdcall]<nint, uint, nint, int, int, uint, uint, void> callback,
        uint processId,
        uint threadId,
        uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWinEvent(nint hook);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }
}
