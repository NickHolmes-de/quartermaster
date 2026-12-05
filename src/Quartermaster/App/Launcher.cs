using System.ComponentModel;
using System.Diagnostics;

namespace Quartermaster.App;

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
}

/// <summary>
/// Opens Explorer on a folder, and the executable's console commands in a terminal (docs/app-commands.md "The Console
/// Commands").
/// </summary>
/// <param name="executable">The executable whose commands are opened; null when it is not known, and then none is.</param>
/// <param name="start">Starts a process, as <see cref="Process.Start(ProcessStartInfo)"/> does.</param>
internal sealed class Launcher(string? executable, Func<ProcessStartInfo, IDisposable?> start) : ILauncher
{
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
}
