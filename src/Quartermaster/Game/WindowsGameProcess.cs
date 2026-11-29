using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Quartermaster.Logging;

namespace Quartermaster.Game;

/// <summary>
/// Finds <c>StarCitizen.exe</c> among the processes, and reads its path and start time on a handle opened
/// for limited query only, which reads none of the game's memory (ADR 0005, CLAUDE.md "Ground Rules").
/// </summary>
internal sealed partial class WindowsGameProcess : IGameProcess
{
    /// <summary><c>ERROR_INSUFFICIENT_BUFFER</c>: the buffer can't hold the path.</summary>
    internal const int ErrorInsufficientBuffer = 122;

    /// <summary>The longest path Windows gives, in characters with its terminating null.</summary>
    internal const int MaxPathLength = 32_768;

    private const int FirstBufferLength = 1024;
    private const uint ProcessQueryLimitedInformation = 0x1000;

    private readonly AppLog? _log;
    private int _lastError;

    /// <param name="log">Takes the code of a call that failed, once until another code or a success; none for a command.</param>
    public WindowsGameProcess(AppLog? log = null)
    {
        _log = log;
    }

    /// <summary>
    /// Asks for the path into <paramref name="name"/>, of <paramref name="length"/> characters, as
    /// <c>QueryFullProcessImageName</c> does: whether it succeeded, and the last error when it did not.
    /// </summary>
    internal delegate (bool Ok, int Error) ImageNameQuery(char[] name, ref uint length);

    /// <summary>
    /// The path the query gives, with a buffer grown and the call repeated while it is too short, up to
    /// <see cref="MaxPathLength"/>, so that a long install path still finds the game; null with the error's code when
    /// it fails otherwise.
    /// </summary>
    internal static string? ReadImageName(ImageNameQuery query, out int error)
    {
        for (var size = FirstBufferLength; ; size *= 2)
        {
            var name = new char[size];
            var length = (uint)size;
            (var ok, error) = query(name, ref length);
            if (ok)
            {
                error = 0;
                return new string(name, 0, (int)length);
            }

            if (error != ErrorInsufficientBuffer || size >= MaxPathLength)
            {
                return null;
            }
        }
    }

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

    private RunningGame? Read(int processId)
    {
        using var handle = OpenProcess(ProcessQueryLimitedInformation, inheritHandle: false, (uint)processId);
        if (handle.IsInvalid)
        {
            Failed("OpenProcess", Marshal.GetLastPInvokeError());
            return null;
        }

        var path = ReadImageName(
            (char[] name, ref uint length) => QueryFullProcessImageName(handle, 0, name, ref length) ? (true, 0) : (false, Marshal.GetLastPInvokeError()),
            out var error);
        if (path is null)
        {
            Failed("QueryFullProcessImageName", error);
            return null;
        }

        _lastError = 0;
        DateTimeOffset? started = GetProcessTimes(handle, out var creation, out _, out _, out _)
            ? DateTimeOffset.FromFileTime(creation)
            : null;
        return new RunningGame(path, started);
    }

    /// <summary>
    /// Logs a call that failed by its error's code, never the path (DATA-6), once until another code or a success,
    /// since the check runs every 5 s.
    /// </summary>
    private void Failed(string call, int error)
    {
        if (error != _lastError)
        {
            _lastError = error;
            _log?.Warning(string.Create(CultureInfo.InvariantCulture, $"{call} on the game's process failed with error {error}, so its path is unknown"));
        }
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
