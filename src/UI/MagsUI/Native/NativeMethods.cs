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
}
