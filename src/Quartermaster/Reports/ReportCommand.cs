using System.CommandLine;
using Quartermaster.App;
using Quartermaster.ConsoleCommands;
using Quartermaster.Ledger;

namespace Quartermaster.Reports;

/// <summary>
/// <c>Quartermaster.exe report [--keep-open]</c>: reads the ledger, derives the runs and the money figures from its
/// records, prints them and exits (docs/app-commands.md "The Console Commands"). It never writes the ledger, and reads it
/// while the background app writes it.
/// </summary>
internal static class ReportCommand
{
    public const string Name = "report";

    public static Command Create()
    {
        var session = new ConsoleSession();
        var command = new Command(Name, "Print what play earned per hour, by activity, ship, contract faction and contract difficulty, with the runs behind each figure.")
        {
            session.KeepOpen,
        };
        command.SetAction((parse, cancellation) => session.RunAsync(
            parse,
            () => RunAsync(Path.Combine(AppFolder.Path, LedgerFile.FileName), Console.Out, Console.Error, TimeProvider.System, TimeZoneInfo.Local, cancellation)));
        return command;
    }

    /// <summary>
    /// Exits 0 when the report was printed, and 1 when the ledger can't be read. The stops are named through the stores
    /// of places in the ledger's folder (<see cref="StopNames.Stores"/>), and as the ledger keeps them without one.
    /// </summary>
    internal static async Task<int> RunAsync(
        string ledgerPath,
        TextWriter output,
        TextWriter error,
        TimeProvider time,
        TimeZoneInfo local,
        CancellationToken cancellationToken)
    {
        var stores = StopNames.Stores(Path.GetDirectoryName(Path.GetFullPath(ledgerPath))!);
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

        ReportWriter.Write(output, LedgerMeasures.Report(loaded.Records, local, ContractFactionFiles.Read(UniverseFile.Paths(Path.GetDirectoryName(Path.GetFullPath(ledgerPath))!))), LedgerLegs.Report(loaded.Records, StopNames.KeysThrough(stores), StopNames.StartsThrough(stores)), loaded, local, time.GetUtcNow(), StopNames.Through(stores));
        return 0;
    }
}
