using System.ComponentModel;
using System.Diagnostics;
using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// The programs the background app opens for the player, so that a test sees what would be started without
/// starting it.
/// </summary>
internal interface ILauncher
{
    /// <summary>Opens a folder for the player, as Explorer does.</summary>
    void OpenFolder(string folder);

    /// <summary>Opens one of the executable's console commands in a terminal for the player.</summary>
    void OpenCommand(string command);

    /// <summary>
    /// Starts the UI executable from beside this one, with <see cref="Contract.OverlayArgument"/> when
    /// <paramref name="overlay"/>, so that it shows the overlay alone, else with its window at <paramref name="page"/>'s
    /// page and section, when given, or with the report window in place of it when <paramref name="report"/>, and not
    /// activated unless <paramref name="activate"/>; null when it started, else why not, as the log may hold it: no path
    /// and no message.
    /// </summary>
    string? OpenUi(bool overlay, AppMessage.ShowPage? page = null, bool activate = true, bool report = false);

    /// <summary>
    /// Passes the right to take the foreground to <paramref name="processId"/>, the pipe's client, only when this
    /// launcher started it as the UI (GAME-24); whether it did.
    /// </summary>
    bool PassTheFront(int processId);

    /// <summary>
    /// Runs this executable as a child process with <paramref name="arguments"/>, each given on its own, directly and
    /// never through the shell, with no window and its output read and dropped (LOCAL-14); its exit code once it ends.
    /// The child is not ended when <paramref name="cancellation"/> is cancelled, only no longer waited for.
    /// </summary>
    /// <exception cref="Win32Exception">Windows refused to start it.</exception>
    /// <exception cref="InvalidOperationException">The executable's path is not known.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellation"/> was cancelled before it ended.</exception>
    Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellation);
}

/// <summary>
/// Opens Explorer on a folder, and the executable's console commands in a terminal (docs/app-commands.md "The Console
/// Commands").
/// </summary>
/// <param name="executable">The executable whose commands are opened; null when it is not known, and then none is.</param>
/// <param name="start">Starts a process, as <see cref="Process.Start(ProcessStartInfo)"/> does.</param>
/// <param name="run">Runs a child process to its end and gives its exit code; null for <see cref="RunToEndAsync"/>.</param>
/// <param name="allowFront">Passes a process the right to take the foreground; null for <c>AllowSetForegroundWindow</c>.</param>
internal sealed class Launcher(
    string? executable,
    Func<ProcessStartInfo, IDisposable?> start,
    Func<ProcessStartInfo, CancellationToken, Task<int>>? run = null,
    Func<int, bool>? allowFront = null) : ILauncher
{
    /// <summary>The UI executable's file name, which the publish puts beside the background app's (ADR 0043).</summary>
    public const string UiExecutableName = "MagsUI.exe";

    // The UI processes this launcher started that still run, each held open, so that Windows can't give its ID to
    // another process while it is held; one that ended, as a start that hands over to a running UI does at once, is
    // let go at the next start or check, so that the list holds only what runs.
    private readonly Lock _gate = new();
    private readonly List<Process> _uiProcesses = [];

    /// <summary>The launcher of the running executable, which starts real processes.</summary>
    public static Launcher ForThisProcess() => new(Environment.ProcessPath, info => Process.Start(info));

    public Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (executable is null || Path.GetDirectoryName(executable) is not { Length: > 0 } folder)
        {
            throw new InvalidOperationException("The executable's path is not known");
        }

        // By the full path this process runs from, never a name Windows searches for, and with each argument on its own,
        // never joined into a command line here (LOCAL-14).
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = folder,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        return (run ?? RunToEndAsync)(info, cancellation);
    }

    /// <summary>
    /// Starts the process and waits for its end; its exit code. Its output and errors are read to their end and dropped,
    /// so that a full pipe never blocks it and none of it reaches the log, and its input is closed, so that it never waits
    /// on the console.
    /// </summary>
    private static async Task<int> RunToEndAsync(ProcessStartInfo info, CancellationToken cancellation)
    {
        using var process = Process.Start(info) ?? throw new InvalidOperationException("No process was started");
        process.StandardInput.Close();
        var drained = Task.WhenAll(
            process.StandardOutput.ReadToEndAsync(CancellationToken.None),
            process.StandardError.ReadToEndAsync(CancellationToken.None));

        // Observed, so that reads a cancelled wait leaves behind fault quietly once the process is disposed; the child
        // runs on to its end, since Windows ignores its writes to a pipe no one reads.
        _ = drained.ContinueWith(static task => _ = task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        await process.WaitForExitAsync(cancellation).ConfigureAwait(false);
        await drained.ConfigureAwait(false);
        return process.ExitCode;
    }

    public void OpenFolder(string folder) =>
        start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = false })?.Dispose();

    /// <summary>
    /// Runs the command, with <c>--keep-open</c>, in a window of its own, which Windows opens in the player's default
    /// terminal.
    /// </summary>
    public void OpenCommand(string command)
    {
        if (executable is null)
        {
            return;
        }

        try
        {
            start(new ProcessStartInfo(executable, $"{command} {ConsoleCommands.ConsoleSession.KeepOpenName}") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            // The player asked for a window and none opened; the menu offers it again.
        }
    }

    /// <summary>
    /// Starts the UI executable directly, never through the shell, so that only the file beside this executable is
    /// started. A UI already running brings its window forward and exits (docs/app.md "The UI Executable").
    /// </summary>
    public string? OpenUi(bool overlay, AppMessage.ShowPage? page = null, bool activate = true, bool report = false)
    {
        if (Path.GetDirectoryName(executable) is not { Length: > 0 } folder)
        {
            return "the executable's folder is not known";
        }

        try
        {
            var info = new ProcessStartInfo(Path.Combine(folder, UiExecutableName)) { UseShellExecute = false, WorkingDirectory = folder };
            if (overlay)
            {
                info.ArgumentList.Add(Contract.OverlayArgument);
            }
            else
            {
                if (report)
                {
                    info.ArgumentList.Add(Contract.ReportArgument);
                }

                if (page is { } shown)
                {
                    info.ArgumentList.Add(Contract.PageArgument);
                    info.ArgumentList.Add(shown.Page.Name);
                    if (shown.Section is { } section)
                    {
                        info.ArgumentList.Add(Contract.SectionArgument);
                        info.ArgumentList.Add(section.Name);
                    }
                }

                if (!activate)
                {
                    info.ArgumentList.Add(Contract.NoActivateArgument);
                }
            }

            var started = start(info);
            if (started is Process process)
            {
                Remember(process);
            }
            else
            {
                started?.Dispose();
            }

            return null;
        }
        catch (Win32Exception e)
        {
            // Windows' error code tells a missing file (2), as in a build that was not published, from one refused (5).
            return $"error {e.NativeErrorCode}";
        }
        catch (InvalidOperationException e)
        {
            return Logging.AppLog.Describe(e);
        }
    }

    public bool PassTheFront(int processId)
    {
        lock (_gate)
        {
            LetEndedGo();
            if (!_uiProcesses.Exists(process => process.Id == processId))
            {
                return false;
            }
        }

        return (allowFront ?? AllowFront)(processId);
    }

    /// <summary>Remembers <paramref name="process"/> as a UI process this launcher started, held until it ends.</summary>
    private void Remember(Process process)
    {
        lock (_gate)
        {
            LetEndedGo();
            _uiProcesses.Add(process);
        }
    }

    // Under the gate: lets go each UI process that ended.
    private void LetEndedGo()
    {
        foreach (var ended in _uiProcesses.Where(HasEnded).ToList())
        {
            _uiProcesses.Remove(ended);
            ended.Dispose();
        }
    }

    private static bool HasEnded(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            // A process whose state can't be read is treated as ended, so that it is never passed the foreground.
            return true;
        }
    }

    private static bool AllowFront(int processId) => Native.NativeMethods.AllowSetForegroundWindow((uint)processId);
}
