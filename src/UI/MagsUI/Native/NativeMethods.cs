using System.Runtime.InteropServices;

namespace MagsUI.Native;

/// <summary>The Windows calls the UI makes beside Avalonia's, source-generated so that they need no reflection.</summary>
internal static partial class NativeMethods
{
    /// <summary>Lets any process take the foreground, until the next input.</summary>
    public const uint ASFW_ANY = unchecked((uint)-1);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(uint processId);

    /// <summary>The index of a window's extended styles.</summary>
    public const int GWL_EXSTYLE = -20;

    /// <summary>A layered window, which a transparent one needs for clicks to pass through.</summary>
    public const long WS_EX_LAYERED = 0x00080000;

    /// <summary>Clicks pass through the window to the one beneath.</summary>
    public const long WS_EX_TRANSPARENT = 0x00000020;

    /// <summary>The window never becomes the foreground one, so that it never takes the focus.</summary>
    public const long WS_EX_NOACTIVATE = 0x08000000;

    /// <summary>A tool window, which neither Alt+Tab nor the taskbar shows.</summary>
    public const long WS_EX_TOOLWINDOW = 0x00000080;

    /// <summary>The window shows on the taskbar, which a tool window must not have.</summary>
    public const long WS_EX_APPWINDOW = 0x00040000;

    /// <summary>A layered window's attributes give its opacity as one alpha.</summary>
    public const uint LWA_ALPHA = 0x00000002;

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    public static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    public static partial nint SetWindowLongPtr(nint window, int index, nint value);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);

    /// <summary>The window handle that puts a window at the top of the topmost windows.</summary>
    public const nint HWND_TOPMOST = -1;

    /// <summary><c>SetWindowPos</c> keeps the window's size.</summary>
    public const uint SWP_NOSIZE = 0x0001;

    /// <summary><c>SetWindowPos</c> keeps the window's place.</summary>
    public const uint SWP_NOMOVE = 0x0002;

    /// <summary><c>SetWindowPos</c> doesn't activate the window.</summary>
    public const uint SWP_NOACTIVATE = 0x0010;

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindow(nint window);

    /// <summary>
    /// Sets <paramref name="window"/>'s extended styles to <paramref name="wanted"/> applied to its own, and its layered
    /// alpha to opaque, so that its own per-pixel transparency is what shows. A read that fails changes nothing, since it
    /// gives 0, which would wipe the styles Avalonia set, the topmost one among them.
    /// </summary>
    public static void SetExtendedStyles(nint window, Func<long, long> wanted)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        if (window == 0)
        {
            return;
        }

        Marshal.SetLastPInvokeError(0);
        var styles = (long)GetWindowLongPtr(window, GWL_EXSTYLE);
        if (styles == 0 && Marshal.GetLastPInvokeError() != 0)
        {
            return;
        }

        var changed = wanted(styles);
        if (changed != styles)
        {
            SetWindowLongPtr(window, GWL_EXSTYLE, (nint)changed);
        }

        // A layered window draws nothing until its attributes are set.
        if ((changed & WS_EX_LAYERED) != 0)
        {
            SetLayeredWindowAttributes(window, 0, 255, LWA_ALPHA);
        }
    }
}
