using System.CommandLine;
using System.Globalization;
using Mags.App;
using Mags.Game;
using Mags.Game.GameLog;
using Mags.GameData.Archive;
using Mags.GameData.Extraction;
using Mags.Reports;
using Mags.Store.Sqlite;

namespace Mags.ConsoleCommands;

/// <summary>
/// <c>Mags.exe game-data update</c> builds the universe's file for one channel from its own <c>Data.p4k</c>,
/// and <c>game-data status</c> says each file's build and whether it matches the game's (ADR 0018, docs/locations.md
/// "The Command", docs/universe-store.md "How the Extraction Writes It"). It reads the game's folder only, and writes
/// only the file. It prints counts, never a place.
/// </summary>
internal static class GameDataCommand
{
    public const string Name = "game-data";

    /// <summary>The subcommand that updates the file, which the Game Data page's child process runs.</summary>
    public const string UpdateName = "update";

    /// <summary>The command the tray menu opens to update the file, before the folder's option.</summary>
    public const string UpdateCommand = "game-data update";

    /// <summary>The option that names the channel's folder.</summary>
    public const string GameFolderName = "--game-folder";

    // The folder of the old JSON stores of places, which nothing reads.
    private const string OldStoreFolder = "places";

    public static Command Create()
    {
        var session = new ConsoleSession();
        var updateFolder = FolderOption();
        var update = new Command(UpdateName, "Build the game's data from its own archive, once after each patch.")
        {
            updateFolder,
            session.KeepOpen,
        };
        update.SetAction((parse, _) => session.RunAsync(parse, () =>
        {
            using var log = ConsoleSession.Log(Console.Error);
            var given = parse.GetValue(updateFolder);
            var install = ConsoleSession.GameFolder(given, log);
            return Task.FromResult(install is null
                ? NoFolder(given, Console.Out)
                : Update(install, AppFolder.Path, TimeProvider.System, Console.Out));
        }));

        var statusFolder = FolderOption();
        var status = new Command("status", "Say each channel's game data's build, and whether it matches the game's last build.")
        {
            statusFolder,
            session.KeepOpen,
        };
        status.SetAction((parse, _) => session.RunAsync(parse, () =>
        {
            using var log = ConsoleSession.Log(Console.Error);
            var given = parse.GetValue(statusFolder);
            var install = ConsoleSession.GameFolder(given, log);
            return Task.FromResult(install is null
                ? NoFolder(given, Console.Out)
                : Status(AppFolder.Path, channel => ChannelFolder(install, channel), Console.Out));
        }));

        return new Command(Name, "Build or check the game's data the voice's answers come from.") { update, status };
    }

    /// <summary>
    /// Builds and writes the universe's file for <paramref name="install"/>'s channel, deletes the channel's old store of
    /// places, and prints one line. Exits 0 when the file is written, 1 when the extraction or the write fails and the file
    /// stays as it was, and 2 when the folder holds no <c>Data.p4k</c>.
    /// </summary>
    internal static int Update(GameInstall install, string appFolder, TimeProvider time, TextWriter output)
    {
        if (!File.Exists(Path.Combine(install.Folder, P4kArchive.FileName)))
        {
            output.WriteLine($"No {P4kArchive.FileName} in the game's {install.Channel} folder: give the channel's folder with {GameFolderName}.");
            return AppCommands.WrongArguments;
        }

        var started = time.GetTimestamp();
        try
        {
            var result = GameDataExtraction.Run(install, time.GetUtcNow());
            var store = result.Places.Store;
            var ships = result.Ships;
            UniverseFile.Write(UniverseFile.PathFor(appFolder, install.Channel), store, ships.Ships, result.Items.Items, result.Blueprints, result.Contracts, result.Mining);
            DeleteOldStore(appFolder, install.Channel);
            var seconds = time.GetElapsedTime(started).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
            output.WriteLine($"Wrote {store.Places.Count} places, {ships.Ships.Count} ships, {result.Items.Items.Count} items, {result.Blueprints.Blueprints.Count} blueprints, {result.Contracts.Contracts.Count} contracts and {result.Mining.Rocks.Count} rocks from {ConsoleText.Clean(store.Channel)}, {ConsoleText.Clean(store.Version)} (build {ConsoleText.Clean(store.Build)}) in {seconds} s{Unknown(result.Places)}{LeftOut(result)}");
            return 0;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or SqliteException or SqliteLoadException)
        {
            output.WriteLine($"The game's data was not updated, and the file stays as it was: {ConsoleText.Clean(e.Message)}");
            return 1;
        }
    }

    /// <summary>
    /// Says, for each channel's universe's file, its build and when it was built, from its header alone, and whether that
    /// matches the last build the channel's <c>Game.log</c> named. Exits 0, or 1 when a file can't be read.
    /// </summary>
    /// <param name="channelFolder">The game's folder for a channel.</param>
    internal static int Status(string appFolder, Func<string, string> channelFolder, TextWriter output)
    {
        var files = UniverseFile.Paths(appFolder);
        if (files.Count == 0)
        {
            output.WriteLine($"No game data yet: run mags {UpdateCommand}.");
            return 0;
        }

        var exit = 0;
        foreach (var path in files)
        {
            var channel = Path.GetFileNameWithoutExtension(path);
            UniverseHeader header;
            try
            {
                header = UniverseFile.ReadHeader(path);
            }
            catch (SqliteLoadException e)
            {
                output.WriteLine($"The game's data can't be read: {ConsoleText.Clean(e.Message)}.");
                return 1;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                output.WriteLine($"{ConsoleText.Clean(channel)}: the game's data can't be read ({ConsoleText.Clean(e.Message)}): run mags {UpdateCommand}.");
                exit = 1;
                continue;
            }

            var built = header.BuiltAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            var line = $"{ConsoleText.Clean(header.Channel)}: {ConsoleText.Clean(header.Version)} (build {ConsoleText.Clean(header.Build)}), built {built}";
            var build = LastBuild(channelFolder(header.Channel));
            output.WriteLine(build is null ? $"{line}; no Game.log names the game's build."
                : UniverseFile.Stale(header.Build, build) ? $"{line}; the game's last build is {ConsoleText.Clean(build)}: run mags {UpdateCommand}."
                : $"{line}; it matches the game's last build.");
        }

        return exit;
    }

    /// <summary>
    /// The build the first line of <c>Game.log</c> in <paramref name="channelFolder"/> names, or null. The log is
    /// opened read-only, shared with a running game (GAME-3).
    /// </summary>
    internal static string? LastBuild(string channelFolder)
    {
        try
        {
            using var file = new FileStream(Path.Combine(channelFolder, "Game.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(file);
            return reader.ReadLine() is { } line && new GameLogParser().Parse(line) is BuildNamedLine { Build: { } build } ? build : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Deletes the channel's old JSON store of places, which nothing reads, <c>places\&lt;CHANNEL&gt;.json</c>,
    /// and the <c>places</c> folder once it is empty, so that no stale store is left in the player's folder. One that
    /// can't be deleted is left, and read by nothing.
    /// </summary>
    internal static void DeleteOldStore(string appFolder, string channel)
    {
        var folder = Path.Combine(appFolder, OldStoreFolder);
        try
        {
            File.Delete(Path.Combine(folder, channel.ToUpperInvariant() + ".json"));
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left as it is: nothing reads it.
        }
    }

    private static string Unknown(PlacesResult result)
    {
        var parts = new List<string>();
        if (result.UnknownKinds.Count > 0)
        {
            parts.Add($"{result.UnknownKinds.Count} {(result.UnknownKinds.Count == 1 ? "type" : "types")}");
        }

        if (result.UnknownServices.Count > 0)
        {
            parts.Add($"{result.UnknownServices.Count} {(result.UnknownServices.Count == 1 ? "amenity" : "amenities")}");
        }

        return parts.Count == 0 ? string.Empty : $", with {string.Join(" and ", parts)} the app doesn't know";
    }

    /// <summary>What the ships', items', blueprints' and contracts' extraction counted and left out, naming none: "; 3 ship names whose records disagree, 2 loadout entries naming no record".</summary>
    private static string LeftOut(GameDataResult result)
    {
        var (ships, items, blueprints) = (result.Ships, result.Items, result.Blueprints);
        var parts = new List<string>();
        if (ships.NamesDisagreeing > 0)
        {
            parts.Add($"{ships.NamesDisagreeing} ship {(ships.NamesDisagreeing == 1 ? "name whose records disagree" : "names whose records disagree")}");
        }

        if (ships.MissingRecords > 0)
        {
            parts.Add($"{ships.MissingRecords} loadout {(ships.MissingRecords == 1 ? "entry" : "entries")} naming no record");
        }

        if (ships.EncryptedLoadouts > 0)
        {
            parts.Add($"{ships.EncryptedLoadouts} encrypted {(ships.EncryptedLoadouts == 1 ? "loadout" : "loadouts")} left out");
        }

        if (ships.UnreadableRecords > 0)
        {
            parts.Add($"{ships.UnreadableRecords} vehicle {(ships.UnreadableRecords == 1 ? "record" : "records")} the app can't read");
        }

        if (items.UnreadableRecords > 0)
        {
            parts.Add($"{items.UnreadableRecords} item {(items.UnreadableRecords == 1 ? "record" : "records")} the app can't read");
        }

        if (blueprints.MissingRecords > 0)
        {
            parts.Add($"{blueprints.MissingRecords} blueprint {(blueprints.MissingRecords == 1 ? "reference" : "references")} naming no record");
        }

        if (blueprints.UnreadableRecords > 0)
        {
            parts.Add($"{blueprints.UnreadableRecords} blueprint, resource or pool {(blueprints.UnreadableRecords == 1 ? "record" : "records")} the app can't read");
        }

        var contracts = result.Contracts;
        if (contracts.MissingRecords > 0)
        {
            parts.Add($"{contracts.MissingRecords} contract {(contracts.MissingRecords == 1 ? "reference" : "references")} naming no record");
        }

        if (contracts.UnreadableRecords > 0)
        {
            parts.Add($"{contracts.UnreadableRecords} contract, faction or standing {(contracts.UnreadableRecords == 1 ? "record" : "records")} the app can't read");
        }

        if (contracts.UnknownPlaces > 0)
        {
            parts.Add($"{contracts.UnknownPlaces} contract {(contracts.UnknownPlaces == 1 ? "place" : "places")} the places lack");
        }

        var mining = result.Mining;
        if (mining.MissingRecords > 0)
        {
            parts.Add($"{mining.MissingRecords} mining {(mining.MissingRecords == 1 ? "reference" : "references")} naming no record");
        }

        if (mining.UnreadableRecords > 0)
        {
            parts.Add($"{mining.UnreadableRecords} mining or refining {(mining.UnreadableRecords == 1 ? "record" : "records")} the app can't read");
        }

        if (mining.UnplacedProviders > 0)
        {
            parts.Add($"{mining.UnplacedProviders} mining {(mining.UnplacedProviders == 1 ? "provider" : "providers")} tied to no place");
        }

        return parts.Count == 0 ? string.Empty : "; " + string.Join(", ", parts);
    }

    private static int NoFolder(string? given, TextWriter output)
    {
        output.WriteLine($"{GameFolderName} {given} names no channel's folder, such as ...\\StarCitizen\\LIVE.");
        return AppCommands.WrongArguments;
    }

    private static Option<string?> FolderOption() => new(GameFolderName)
    {
        Description = "The channel's folder, which holds Data.p4k; the running game's, or LIVE in the default install folder, when left out.",
    };

    /// <summary>The same channel's sibling for another channel: <c>...\StarCitizen\PTU</c> beside <c>...\StarCitizen\LIVE</c>.</summary>
    private static string ChannelFolder(GameInstall install, string channel) =>
        Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(install.Folder)) ?? install.Folder, channel);
}
