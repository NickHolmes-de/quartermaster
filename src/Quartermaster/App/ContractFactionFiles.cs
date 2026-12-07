using Quartermaster.Ledger;
using Quartermaster.Store.Sqlite;

namespace Quartermaster.App;

/// <summary>
/// The contracts' factions of every universe's file in the app's folder, LIVE's first and then by channel, as the report
/// reads the places' stores (ADR 0029 "Which store"). The ledger's load reads them itself, so that the report and the
/// store name the same faction whether voice is on or not. A file that is missing, refused or unreadable is left out,
/// and with no SQLite every file is.
/// </summary>
/// <param name="appFolder">The app's folder, which holds the <c>universe</c> folder.</param>
internal sealed class ContractFactionFiles(string appFolder)
{
    private readonly Lock _gate = new();

    // The files' stamps the factions were last read from, so that they are read again only when one changes.
    private ((string Path, FileStamp Stamp)[] Files, ContractFactions Factions)? _read;

    /// <summary>The factions of every file now, read again only when a file has been added, changed or removed.</summary>
    public ContractFactions Current()
    {
        var paths = UniverseFile.Paths(appFolder);
        var files = paths.Select(path => (path, FileStamp.Of(path))).ToArray();
        lock (_gate)
        {
            if (_read is { } read && read.Files.SequenceEqual(files))
            {
                return read.Factions;
            }
        }

        var (factions, whole) = ReadAll(paths);

        // A file that failed to read is read again at the next call, so that a passing lock doesn't hide its factions.
        lock (_gate)
        {
            _read = whole ? (files, factions) : null;
        }

        return factions;
    }

    /// <summary>The factions of the files at <paramref name="paths"/>, in their order, each read once and closed.</summary>
    public static ContractFactions Read(IReadOnlyList<string> paths) => ReadAll(paths).Factions;

    /// <summary>The factions of the files, and whether every file was read.</summary>
    private static (ContractFactions Factions, bool Whole) ReadAll(IReadOnlyList<string> paths)
    {
        var whole = true;
        var stores = new List<(string Channel, IEnumerable<StoreContract> Contracts)>();
        foreach (var path in paths)
        {
            try
            {
                var (channel, contracts) = UniverseFile.ReadContracts(path);
                stores.Add((channel, contracts));
            }
            catch (SqliteLoadException)
            {
                // No SQLite: no file can be read, and every faction is the issuer's or the giver's.
                whole = false;
                break;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or SqliteException)
            {
                // A file that can't be read names no faction.
                whole = false;
            }
        }

        return (new ContractFactions(stores), whole);
    }
}
