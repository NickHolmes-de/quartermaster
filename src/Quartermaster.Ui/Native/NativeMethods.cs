using System.Runtime.InteropServices;

namespace Quartermaster.Ui.Native;

/// <summary>The Windows calls the UI makes beside Avalonia's, source-generated so that they need no reflection.</summary>
internal static partial class NativeMethods
{
    /// <summary>Lets any process take the foreground, until the next input.</summary>
    public const uint ASFW_ANY = unchecked((uint)-1);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(uint processId);
}
