using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Mags.Logging;
using Microsoft.Win32.SafeHandles;

namespace Mags.Game;

/// <summary>
/// Finds <c>StarCitizen.exe</c> among the processes, and reads its path and start time on a handle opened
/// for limited query only, which reads none of the game's memory (docs/game.md "Reading the Process", CLAUDE.md "Ground Rules").
/// </summary>
public sealed partial class WindowsGameProcess : IGameProcess
{
    /// <summary><c>ERROR_INSUFFICIENT_BUFFER</c>: the buffer can't hold the path.</summary>
    internal const int ErrorInsufficientBuffer = 122;

    /// <summary>The longest path Windows gives, in characters with its terminating null.</summary>
    internal const int MaxPathLength = 32_768;

    private const int FirstBufferLength = 1024;
    private const uint ProcessQueryLimitedInformation = 0x1000;

    private readonly AppLog? _log;
    private int _lastError;

    // The process found last, by its id and creation time, so that its path is read, and its string made, only at its start.
    private (int Id, long Created, RunningGame Game)? _last;

    /// <param name="log">Takes the code of a call that failed, once until another code or a success; none for a command.</param>
    public WindowsGameProcess(AppLog? log = null)
    {
        _log = log;
    }

    /// <summary>
    /// Asks for the path into <paramref name="name"/>, of <paramref name="length"/> characters, as
    /// <c>QueryFullProcessImageName</c> does: whether it succeeded, and the last error when it did not.
    /// </summary>
    internal delegate (bool Ok, int Error) ImageNameQuery(Span<char> name, ref uint length);

    /// <summary>
    /// The path the query gives, read into the stack first and into a rented buffer, grown and the call repeated, while
    /// it is too short, up to <see cref="MaxPathLength"/>, so that a long install path still finds the game; null with
    /// the error's code when it fails otherwise.
    /// </summary>
    internal static string? ReadImageName(ImageNameQuery query, out int error)
    {
        Span<char> first = stackalloc char[FirstBufferLength];
        if (Query(query, first, out error) is { } path)
        {
            return path;
        }

        for (var size = FirstBufferLength * 2; error == ErrorInsufficientBuffer && size <= MaxPathLength; size *= 2)
        {
            var rented = ArrayPool<char>.Shared.Rent(size);
            try
            {
                if (Query(query, rented.AsSpan(0, size), out error) is { } longer)
                {
                    return longer;
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }

        return null;
    }

    private static string? Query(ImageNameQuery query, Span<char> name, out int error)
    {
        var length = (uint)name.Length;
        (var ok, error) = query(name, ref length);
        if (!ok)
        {
            return null;
        }

        error = 0;
        return new string(name[..(int)Math.Min(length, (uint)name.Length)]);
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

            return new RunningGame(null, null, processes[0].Id);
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

        long? created = GetProcessTimes(handle, out var creation, out _, out _, out _) ? creation : null;
        if (created is { } known && _last is { } last && last.Id == processId && last.Created == known)
        {
            // The same run as at the last check: its path is the one read at its start.
            _lastError = 0;
            return last.Game;
        }

        var path = PathOf(handle, out var error);
        if (path is null)
        {
            Failed("QueryFullProcessImageName", error);
            return null;
        }

        _lastError = 0;
        var game = new RunningGame(path, created is { } time ? DateTimeOffset.FromFileTime(time) : null, processId);
        _last = created is { } run ? (processId, run, game) : null;
        return game;
    }

    // A method of its own, so that the closure over the handle is made only when a path is read, at a start.
    private static string? PathOf(SafeProcessHandle handle, out int error) => ReadImageName(
        (Span<char> name, ref uint length) => QueryFullProcessImageName(handle, 0, name, ref length) ? (true, 0) : (false, Marshal.GetLastPInvokeError()),
        out error);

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
    private static partial bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, Span<char> name, ref uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessTimes(
        SafeProcessHandle process,
        out long creationTime,
        out long exitTime,
        out long kernelTime,
        out long userTime);
}
