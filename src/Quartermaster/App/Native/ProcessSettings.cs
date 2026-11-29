using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Quartermaster.Logging;

namespace Quartermaster.App.Native;

/// <summary>
/// Keeps the app out of the game's way: below-normal priority, and EcoQoS, so that it never competes with the
/// game for a core (docs/app.md "The Process").
/// </summary>
internal static partial class ProcessSettings
{
    private const int ProcessPowerThrottling = 4;
    private const uint PowerThrottlingCurrentVersion = 1;
    private const uint PowerThrottlingExecutionSpeed = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    /// <summary>
    /// Lowers the process's priority and asks for EcoQoS. A refusal is logged and the app goes on, since it only
    /// costs the game's share.
    /// </summary>
    public static void KeepOutOfTheWay(AppLog log)
    {
        using var process = Process.GetCurrentProcess();
        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or PlatformNotSupportedException)
        {
            log.Warning($"The priority can't be lowered: {e.GetType().Name}");
        }

        var state = new PowerThrottlingState
        {
            Version = PowerThrottlingCurrentVersion,
            ControlMask = PowerThrottlingExecutionSpeed,
            StateMask = PowerThrottlingExecutionSpeed,
        };
        if (!SetProcessInformation(process.SafeHandle, ProcessPowerThrottling, in state, (uint)Unsafe.SizeOf<PowerThrottlingState>()))
        {
            log.Warning($"EcoQoS can't be asked for: error {Marshal.GetLastPInvokeError()}");
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessInformation(
        SafeProcessHandle process,
        int informationClass,
        in PowerThrottlingState information,
        uint size);
}
