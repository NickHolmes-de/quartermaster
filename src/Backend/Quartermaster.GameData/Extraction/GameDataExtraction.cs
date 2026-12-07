using Quartermaster.Game;
using Quartermaster.GameData.Archive;
using Quartermaster.GameData.DataForge;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// Builds a channel's game data from its own <c>Data.p4k</c> (ADR 0018, docs/universe-store.md "How the Extraction
/// Writes It"): one pass over the archive's directory, the DataForge database and the English text read once, then the
/// places (<see cref="PlacesExtraction"/>), the ships (<see cref="ShipsExtraction"/>), the items
/// (<see cref="ItemsExtraction"/>), the blueprints (<see cref="BlueprintsExtraction"/>), the contracts
/// (<see cref="ContractsExtraction"/>) and the mining (<see cref="MiningExtraction"/>) built from them. It only reads the game's folder.
/// </summary>
public static class GameDataExtraction
{
    /// <summary>
    /// The DataForge database's path in the archive.
    /// </summary>
    internal const string DatabaseEntry = @"Data\Game2.dcb";

    /// <summary>
    /// The English text's path in the archive.
    /// </summary>
    internal const string TextEntry = @"Data\Localization\english\global.ini";

    /// <summary>
    /// The game data for the channel <paramref name="install"/> names, built at <paramref name="builtAt"/>.
    /// </summary>
    /// <exception cref="FileNotFoundException">The folder holds no <c>build_manifest.id</c>.</exception>
    /// <exception cref="InvalidDataException">The archive lacks the database or the text, or one of them can't be read.</exception>
    public static GameDataResult Run(GameInstall install, DateTimeOffset builtAt)
    {
        ArgumentNullException.ThrowIfNull(install);
        var manifest = BuildManifest.Read(install.Folder);
        using var archive = P4kArchive.Open(Path.Combine(install.Folder, P4kArchive.FileName));

        // One pass over the directory finds the database, the text and every container of the systems.
        P4kEntry? database = null;
        P4kEntry? text = null;
        var containers = new Dictionary<string, P4kEntry>(StringComparer.Ordinal);
        foreach (var entry in archive.ReadDirectory(IsWanted))
        {
            if (entry.Name.Equals(DatabaseEntry, StringComparison.OrdinalIgnoreCase))
            {
                database = entry;
            }
            else if (entry.Name.Equals(TextEntry, StringComparison.OrdinalIgnoreCase))
            {
                text = entry;
            }
            else if (PlacesExtraction.IsContainer(entry.Name))
            {
                containers.TryAdd(entry.Name.ToLowerInvariant(), entry);
            }
        }

        var records = DataForgeDatabase.Read(archive.Read(database ?? throw new InvalidDataException($"The archive holds no {DatabaseEntry}")));
        var names = GlobalIni.Parse(archive.Read(text ?? throw new InvalidDataException($"The archive holds no {TextEntry}")));
        return Build(records, names, PlacesExtraction.Run(archive, containers, records, names, install.Channel, manifest, builtAt));
    }

    /// <summary>
    /// The ships, the blueprints, the items, the contracts and the mining of <paramref name="records"/> beside
    /// <paramref name="places"/>, each item record read once for the ships and the items, which keep those the ships'
    /// loadouts hold and the blueprints make, and the contracts' areas and the mining providers tied to the places.
    /// </summary>
    internal static GameDataResult Build(DataForgeDatabase records, GlobalIni names, PlacesResult places)
    {
        var items = new ItemReader();
        var stockItems = new HashSet<Guid>();
        var crafted = new HashSet<Guid>();
        var ships = ShipsExtraction.Build(records, names, items, stockItems);
        var blueprints = BlueprintsExtraction.Build(records, names, crafted);
        var placeKeys = places.Store.Places.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var contracts = ContractsExtraction.Build(records, names, placeKeys);
        return new GameDataResult(places, ships, ItemsExtraction.Build(records, names, items, stockItems, crafted), blueprints, contracts, MiningExtraction.Build(records, names, places.Providers, placeKeys));
    }

    /// <summary>Whether <see cref="Run"/> wants a directory entry: the database, the text or a container of the systems.</summary>
    private static bool IsWanted(ReadOnlySpan<char> name) =>
        name.Equals(DatabaseEntry, StringComparison.OrdinalIgnoreCase)
        || name.Equals(TextEntry, StringComparison.OrdinalIgnoreCase)
        || PlacesExtraction.IsContainer(name);
}
