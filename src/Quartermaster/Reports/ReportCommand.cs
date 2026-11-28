using System.CommandLine;
using System.Text;
using Quartermaster.App;
using Quartermaster.App.Native;
using Quartermaster.Ledger;

namespace Quartermaster.Reports;

/// <summary>
/// <c>Quartermaster.exe report [--keep-open]</c>: reads the ledger, derives the runs and the money figures from its
/// records, prints them and exits (docs/app.md "The Console Commands"). It never writes the ledger, and reads it
/// while the background app writes it.
/// </summary>
internal static class ReportCommand
{
    public const string Name = "report";

    /// <summary>The option the tray menu passes, so that the window stays until the player has read it.</summary>
    public const string KeepOpen = "--keep-open";

    public static Command Create()
    {
        var keepOpen = new Option<bool>(KeepOpen) { Description = "Wait for Enter before the command exits, so that a window opened for it stays." };
        var command = new Command(Name, "Print what play earned per hour, by activity, ship and contract faction, with the runs behind each figure.")
        {
            keepOpen,
        };
        command.SetAction(async (parse, cancellation) =>
        {
            if (OperatingSystem.IsWindows())
            {
                EnsureConsole();
            }

            var exit = await RunAsync(Path.Combine(AppFolder.Path, LedgerFile.FileName), Console.Out, Console.Error, TimeProvider.System, TimeZoneInfo.Local, cancellation);
            if (parse.GetValue(keepOpen))
            {
                Console.Out.WriteLine();
                Console.Out.WriteLine("Press Enter to close this window.");
                Console.In.ReadLine();
            }

            return exit;
        });
        return command;
    }

    /// <summary>Exits 0 when the report was printed, and 1 when the ledger can't be read.</summary>
    internal static async Task<int> RunAsync(
        string ledgerPath,
        TextWriter output,
        TextWriter error,
        TimeProvider time,
        TimeZoneInfo local,
        CancellationToken cancellationToken)
    {
        LedgerLoad loaded;
        try
        {
            loaded = await LedgerFile.ReadAsync(ledgerPath, Task.Delay, cancellationToken);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"Cannot read the ledger: {ConsoleText.Clean(e.Message)}");
            return 1;
        }

        ReportWriter.Write(output, LedgerMeasures.Report(loaded.Records, local), loaded, local, time.GetUtcNow());
        return 0;
    }

    /// <summary>
    /// Opens a console window when the process has none, as when the manifest's detached policy gave it none or the
    /// tray started it, and points the standard streams at it. Nothing has been written to the console before.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void EnsureConsole()
    {
        if (NativeMethods.GetConsoleWindow() != 0 || !NativeMethods.AllocConsole())
        {
            return;
        }

        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
        Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
        Console.SetIn(new StreamReader(Console.OpenStandardInput(), utf8));
    }
}
