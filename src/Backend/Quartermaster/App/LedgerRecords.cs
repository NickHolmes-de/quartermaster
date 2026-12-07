using Quartermaster.Ledger;

namespace Quartermaster.App;

/// <summary>The ledger's records as the store, the debriefs and the trip's fuel read them, from the ledger's file.</summary>
internal static class LedgerRecords
{
    /// <summary>
    /// Reads the ledger's file at <paramref name="path"/>; no records when it is missing or can't be read, so that what
    /// reads them finds an empty ledger.
    /// </summary>
    public static Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> FromFile(string path) => async cancellation =>
    {
        try
        {
            return (await LedgerFile.ReadAsync(path, Task.Delay, cancellation)).Records;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    };
}
