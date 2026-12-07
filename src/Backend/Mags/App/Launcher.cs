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
    /// <paramref name="overlay"/>, so that it shows the overlay alone, else with its window at <paramref name="page"/>,
    /// when given, and not activated unless <paramref name="activate"/>; null when it started, else why not, as the log
    /// may hold it: no path and no message.
    /// </summary>
    string? OpenUi(bool overlay, SettingsPage? page = null, bool activate = true);
}

/// <summary>
/// Opens Explorer on a folder, and the executable's console commands in a terminal (docs/app-commands.md "The Console
/// Commands").
/// </summary>
/// <param name="executable">The executable whose commands are opened; null when it is not known, and then none is.</param>
/// <param name="start">Starts a process, as <see cref="Process.Start(ProcessStartInfo)"/> does.</param>
internal sealed class Launcher(string? executable, Func<ProcessStartInfo, IDisposable?> start) : ILauncher
{
    /// <summary>The UI executable's file name, which the publish puts beside the background app's (ADR 0043).</summary>
    public const string UiExecutableName = "MagsUI.exe";

    /// <summary>The launcher of the running executable, which starts real processes.</summary>
    public static Launcher ForThisProcess() => new(Environment.ProcessPath, info => Process.Start(info));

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
    public string? OpenUi(bool overlay, SettingsPage? page = null, bool activate = true)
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
                if (page is { } shown)
                {
                    info.ArgumentList.Add(Contract.PageArgument);
                    info.ArgumentList.Add(shown.Name);
                }

                if (!activate)
                {
                    info.ArgumentList.Add(Contract.NoActivateArgument);
                }
            }

            start(info)?.Dispose();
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
}
