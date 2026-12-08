using System.CommandLine;
using System.Runtime.InteropServices;
using System.Text;
using Mags.App;
using Mags.Game;
using Mags.Logging;
using Mags.Reports;

namespace Mags.ConsoleCommands;

/// <summary>
/// The console a player's command talks to (docs/app-commands.md "The Console Commands"): the <c>--keep-open</c> option the
/// tray menu passes, a window of its own when the process has no console, and the wait for Enter before it exits.
/// </summary>
internal sealed partial class ConsoleSession
{
    /// <summary>The option the tray menu passes, so that the window stays until the player has read it.</summary>
    public const string KeepOpenName = "--keep-open";

    /// <summary>The option, to add to a command.</summary>
    public Option<bool> KeepOpen { get; } = new(KeepOpenName) { Description = "Wait for Enter before the command exits, so that a window opened for it stays." };

    /// <summary>
    /// A command's log, to <paramref name="writer"/> and never to the app's log, with the user's profile, so that
    /// every command's log scrubs paths the same way (DATA-6). Every command makes its log here.
    /// </summary>
    public static AppLog Log(TextWriter writer, TimeProvider? time = null) =>
        new(writer, time ?? TimeProvider.System, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>The settings in the app's folder, as every command reads and writes them.</summary>
    public static SettingsStore Settings(AppLog log) => new(Path.Combine(AppFolder.Path, SettingsStore.FileName), log);

    /// <summary>
    /// The game's folder for a command, in <see cref="GameFolders.Find"/>'s order: <paramref name="given"/>, the running
    /// game's, the setting's, then the default. Null when the folder given names no channel's folder.
    /// </summary>
    public static GameInstall? GameFolder(string? given, AppLog log) =>
        GameFolders.Find(given, () => GameFolders.Of(new WindowsGameProcess().Find()), () => SettingFolder(log), GameFolders.Default);

    /// <summary>
    /// The running game's folder (<see cref="GameFolders.WhileRunning"/>): its process's, or the setting's when Windows
    /// refuses the process's path; null while the game is not running.
    /// </summary>
    public static GameInstall? RunningGameFolder(AppLog log)
    {
        var game = new WindowsGameProcess().Find();
        return GameFolders.WhileRunning(game is not null, GameFolders.Of(game), () => SettingFolder(log));
    }

    /// <summary>The settings' game folder once checked (GAME-21), with why one is not used written to the command's log.</summary>
    private static GameInstall? SettingFolder(AppLog log) => GameFolderCheck.OnDisk.Install(Settings(log).Load().GameFolder, log);

    /// <summary>
    /// Opens a console when the process has none, runs <paramref name="command"/>, and with <c>--keep-open</c> waits
    /// for Enter, even when the command failed. The command reads the console's streams only once it runs, so that it
    /// gets the new console's.
    /// </summary>
    public Task<int> RunAsync(ParseResult parse, Func<Task<int>> command)
    {
        Ensure();
        return RunAsync(parse, command, Console.In, Console.Out, Console.Error);
    }

    /// <summary>
    /// Runs <paramref name="command"/>; one that throws has its error printed, cleaned (ADR 0008), and exits 1, and the
    /// wait for Enter comes after it, so that a window the tray opened stays until the player has read the error.
    /// </summary>
    internal async Task<int> RunAsync(ParseResult parse, Func<Task<int>> command, TextReader input, TextWriter output, TextWriter error)
    {
        try
        {
            return await command();
        }
        catch (Exception e)
        {
            await error.WriteLineAsync($"The command failed: {ConsoleText.Clean(e.Message)}");
            return 1;
        }
        finally
        {
            WaitIfAsked(parse, input, output);
        }
    }

    /// <summary>With <c>--keep-open</c>, says so and waits for a line, or the end of the input.</summary>
    internal void WaitIfAsked(ParseResult parse, TextReader input, TextWriter output)
    {
        if (!parse.GetValue(KeepOpen))
        {
            return;
        }

        output.WriteLine();
        output.WriteLine("Press Enter to close this window.");
        input.ReadLine();
    }

    /// <summary>
    /// Opens a console window when the process has none, as when the manifest's detached policy gave it none or the
    /// tray started it, and points the standard streams at it. Nothing has been written to the console before. Output
    /// redirected, as the Game Data page's child process has it, opens none, so that no window shows over the game and
    /// the output goes where it was sent.
    /// </summary>
    private static void Ensure()
    {
        if (!OperatingSystem.IsWindows() || Console.IsOutputRedirected || GetConsoleWindow() != 0 || !AllocConsole())
        {
            return;
        }

        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
        Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
        Console.SetIn(new StreamReader(Console.OpenStandardInput(), utf8));
    }

    /// <summary>The console window of the process; 0 when it has none, as when it starts detached.</summary>
    [LibraryImport("kernel32.dll")]
    private static partial nint GetConsoleWindow();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllocConsole();
}
