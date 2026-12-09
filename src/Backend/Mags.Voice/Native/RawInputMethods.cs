using System.Runtime.InteropServices;

namespace Mags.Voice.Native;

/// <summary>
/// The calls into Windows that the Raw Input reader and the push-to-talk buttons need: a message-only window, Raw Input and the HID
/// parser, source-generated with <c>LibraryImport</c> so that they need no reflection under NativeAOT
/// (docs/voice-listening.md "Reading the Button"). No hook is ever installed (DATA-21).
/// </summary>
internal static partial class RawInputMethods
{
    public const uint WM_CLOSE = 0x0010;
    public const uint WM_DESTROY = 0x0002;
    public const uint WM_INPUT_DEVICE_CHANGE = 0x00FE;
    public const uint WM_INPUT = 0x00FF;
    public const uint WM_APP = 0x8000;

    public const uint SMTO_ABORTIFHUNG = 0x0002;
    public const int ERROR_INVALID_WINDOW_HANDLE = 1400;
    public const int ERROR_TIMEOUT = 1460;

    /// <summary>The parent that makes a window message-only.</summary>
    public const nint HWND_MESSAGE = -3;

    public const uint RIDEV_INPUTSINK = 0x00000100;
    public const uint RIDEV_DEVNOTIFY = 0x00002000;
    public const uint RIDEV_REMOVE = 0x00000001;

    public const uint RID_INPUT = 0x10000003;
    public const uint RID_HEADER = 0x10000005;
    public const uint RIDI_PREPARSEDDATA = 0x20000005;
    public const uint RIDI_DEVICENAME = 0x20000007;
    public const uint RIDI_DEVICEINFO = 0x2000000B;

    public const uint RIM_TYPEKEYBOARD = 1;
    public const uint RIM_TYPEHID = 2;

    public const ushort RI_KEY_BREAK = 0x01;
    public const ushort RI_KEY_E0 = 0x02;
    public const ushort RI_KEY_E1 = 0x04;

    public const ushort UsagePageGeneric = 0x01;
    public const ushort UsageJoystick = 0x04;
    public const ushort UsageGamepad = 0x05;
    public const ushort UsageKeyboard = 0x06;

    /// <summary><c>HidP_Input</c>, the report type a button's state is in.</summary>
    public const int HidPInput = 0;

    /// <summary><c>HIDP_STATUS_SUCCESS</c>.</summary>
    public const int HidPSuccess = 0x00110000;

    /// <summary>The size of <c>RAWINPUTHEADER</c> on x64, the one runtime the app ships for (ADR 0001).</summary>
    public const int HeaderSize = 24;

    /// <summary>The size of <c>RID_DEVICE_INFO</c>.</summary>
    public const int DeviceInfoSize = 32;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    public delegate nint WindowProc(nint window, uint message, nuint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowClass
    {
        public uint Size;
        public uint Style;
        public nint Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public nint MenuName;
        public nint ClassName;
        public nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Message
    {
        public nint Window;
        public uint Id;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public nint Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RawInputDeviceListItem
    {
        public nint Device;
        public uint Type;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint GetModuleHandle(string? name);

    [LibraryImport("user32.dll", EntryPoint = "RegisterClassExW", SetLastError = true)]
    public static partial ushort RegisterClass(in WindowClass windowClass);

    [LibraryImport("user32.dll", EntryPoint = "UnregisterClassW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnregisterClass(nint className, nint instance);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindow(
        uint extendedStyle,
        nint className,
        string windowName,
        uint style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        nint parameter);

    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")]
    public static partial nint DefWindowProc(nint window, uint message, nuint wParam, nint lParam);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyWindow(nint window);

    [LibraryImport("user32.dll", EntryPoint = "GetMessageW")]
    public static partial int GetMessage(out Message message, nint window, uint filterMin, uint filterMax);

    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")]
    public static partial nint DispatchMessage(in Message message);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessage(nint window, uint message, nuint wParam, nint lParam);

    /// <summary>Nonzero when the window answered within <paramref name="timeout"/> milliseconds, with its answer in <paramref name="result"/>.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true)]
    public static partial nint SendMessageTimeout(nint window, uint message, nuint wParam, nint lParam, uint flags, uint timeout, out nint result);

    [LibraryImport("user32.dll")]
    public static partial void PostQuitMessage(int exitCode);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RegisterRawInputDevices([In] RawInputDevice[] devices, uint count, uint size);

    /// <summary>The size of an input's data in <paramref name="size"/>, when <paramref name="data"/> is 0.</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial uint GetRawInputData(nint rawInput, uint command, nint data, ref uint size, uint headerSize);

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial uint GetRawInputData(nint rawInput, uint command, Span<byte> data, ref uint size, uint headerSize);

    [LibraryImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", SetLastError = true)]
    public static partial uint GetRawInputDeviceInfo(nint device, uint command, nint data, ref uint size);

    [LibraryImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint GetRawInputDeviceInfo(nint device, uint command, Span<char> data, ref uint size);

    [LibraryImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", SetLastError = true)]
    public static partial uint GetRawInputDeviceInfo(nint device, uint command, Span<byte> data, ref uint size);

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial uint GetRawInputDeviceList([Out] RawInputDeviceListItem[]? devices, ref uint count, uint size);

    [LibraryImport("user32.dll", EntryPoint = "GetKeyNameTextW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int GetKeyNameText(int lParam, Span<char> text, int size);

    [LibraryImport("hid.dll")]
    public static partial int HidP_GetUsages(
        int reportType,
        ushort usagePage,
        ushort linkCollection,
        Span<ushort> usages,
        ref uint usageLength,
        nint preparsedData,
        ReadOnlySpan<byte> report,
        uint reportLength);

    [LibraryImport("hid.dll")]
    public static partial uint HidP_MaxUsageListLength(int reportType, ushort usagePage, nint preparsedData);

    [LibraryImport("hid.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool HidD_GetProductString(Microsoft.Win32.SafeHandles.SafeFileHandle device, Span<char> buffer, uint length);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(
        string name,
        uint access,
        uint share,
        nint security,
        uint creation,
        uint flags,
        nint template);
}
