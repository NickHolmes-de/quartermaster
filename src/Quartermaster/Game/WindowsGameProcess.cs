using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Quartermaster.Game;

/// <summary>
/// Finds <c>StarCitizen.exe</c> among the processes, and reads its path and start time on a handle opened
/// for limited query only, which reads none of the game's memory (ADR 0005, CLAUDE.md "Ground Rules").
/// </summary>
internal sealed partial class WindowsGameProcess : IGameProcess
{
    private const uint ProcessQueryLimitedInformation = 0x1000;

    public RunningGame? Find()
    {
        // The list of processes is a snapshot of the system's, and opens no handle to any of them.
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(GameInstall.ExecutableName));
        try
        {
            if (processes.Length == 0)
            {
                return null;
            }

            foreach (var process in processes)
            {
                if (Read(process.Id) is { } read)
                {
                    return read;
                }
            }

            return new RunningGame(null, null);
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    private static RunningGame? Read(int processId)
    {
        using var handle = OpenProcess(ProcessQueryLimitedInformation, inheritHandle: false, (uint)processId);
        if (handle.IsInvalid)
        {
            return null;
        }

        var name = new char[1024];
        var length = (uint)name.Length;
        if (!QueryFullProcessImageName(handle, 0, name, ref length))
        {
            return null;
        }

        DateTimeOffset? started = GetProcessTimes(handle, out var creation, out _, out _, out _)
            ? DateTimeOffset.FromFileTime(creation)
            : null;
        return new RunningGame(new string(name, 0, (int)length), started);
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial SafeProcessHandle OpenProcess(
        uint desiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandle,
        uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, [Out] char[] name, ref uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessTimes(
        SafeProcessHandle process,
        out long creationTime,
        out long exitTime,
        out long kernelTime,
        out long userTime);
}
