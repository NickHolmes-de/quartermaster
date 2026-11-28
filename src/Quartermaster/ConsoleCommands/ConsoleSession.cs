using System.CommandLine;
using System.Runtime.InteropServices;
using System.Text;

namespace Quartermaster.ConsoleCommands;

/// <summary>
/// The console a player's command talks to (docs/app.md "The Console Commands"): the <c>--keep-open</c> option the
/// tray menu passes, a window of its own when the process has no console, and the wait for Enter before it exits.
/// </summary>
internal sealed partial class ConsoleSession
{
    /// <summary>The option the tray menu passes, so that the window stays until the player has read it.</summary>
    public const string KeepOpenName = "--keep-open";

    /// <summary>The option, to add to a command.</summary>
    public Option<bool> KeepOpen { get; } = new(KeepOpenName) { Description = "Wait for Enter before the command exits, so that a window opened for it stays." };

    /// <summary>
    /// Opens a console when the process has none, runs <paramref name="command"/>, and with <c>--keep-open</c> waits
    /// for Enter. The command reads the console's streams only once it runs, so that it gets the new console's.
    /// </summary>
    public async Task<int> RunAsync(ParseResult parse, Func<Task<int>> command)
    {
        Ensure();
        var exit = await command();
        WaitIfAsked(parse, Console.In, Console.Out);
        return exit;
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
    /// tray started it, and points the standard streams at it. Nothing has been written to the console before.
    /// </summary>
    private static void Ensure()
    {
        if (!OperatingSystem.IsWindows() || GetConsoleWindow() != 0 || !AllocConsole())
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
