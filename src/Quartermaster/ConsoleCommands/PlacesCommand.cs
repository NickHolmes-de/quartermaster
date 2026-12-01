using System.CommandLine;
using System.Globalization;
using Quartermaster.App;
using Quartermaster.Game;
using Quartermaster.Game.GameLog;
using Quartermaster.GameData.Extraction;
using Quartermaster.Logging;
using Quartermaster.Places;
using Quartermaster.Reports;

namespace Quartermaster.ConsoleCommands;

/// <summary>
/// <c>Quartermaster.exe places update</c> builds the store of places for one channel from its own <c>Data.p4k</c>,
/// and <c>places status</c> says each store's build and whether it matches the game's (ADR 0018, docs/locations.md
/// "The Command"). It reads the game's folder only, and writes only the store. It prints counts, never a place, and the
/// </summary>
internal static class PlacesCommand
{
    public const string Name = "places";

    /// <summary>The command the tray menu opens to update the store, before the folder's option.</summary>
    public const string UpdateCommand = "places update";

    /// <summary>The option that names the channel's folder.</summary>
    public const string GameFolderName = "--game-folder";

    public static Command Create()
    {
        var session = new ConsoleSession();
        var updateFolder = FolderOption();
        var update = new Command("update", "Build the store of places from the game's own archive, once after each patch.")
        {
            updateFolder,
            session.KeepOpen,
        };
        update.SetAction((parse, _) => session.RunAsync(parse, () =>
        {
            using var log = ConsoleLog();
            var given = parse.GetValue(updateFolder);
            var install = FindFolder(given, RunningExecutable, () => SettingFolder(log), DefaultFolder());
            return Task.FromResult(install is null
                ? NoFolder(given, Console.Out)
                : Update(install, AppFolder.Path, TimeProvider.System, Console.Out));
        }));

        var statusFolder = FolderOption();
        var status = new Command("status", "Say each store of places' build, and whether it matches the game's last build.")
        {
            statusFolder,
            session.KeepOpen,
        };
        status.SetAction((parse, _) => session.RunAsync(parse, () =>
        {
            using var log = ConsoleLog();
            var given = parse.GetValue(statusFolder);
            var install = FindFolder(given, RunningExecutable, () => SettingFolder(log), DefaultFolder());
            return Task.FromResult(install is null
                ? NoFolder(given, Console.Out)
                : Status(AppFolder.Path, channel => ChannelFolder(install, channel), Console.Out));
        }));

        return new Command(Name, "Build or check the store of places the voice's answers come from.") { update, status };
    }

    /// <summary>
    /// The channel's folder: the one given; otherwise the running game's; otherwise the setting's override; otherwise
    /// LIVE in the default install folder (docs/locations.md "The Command"). Null when the one given names no
    /// channel's folder.
    /// </summary>
    internal static GameInstall? FindFolder(string? given, Func<string?> runningExecutable, Func<string?> setting, string defaultFolder)
    {
        if (!string.IsNullOrWhiteSpace(given))
        {
            return GameInstall.FromSetting(given);
        }

        return (runningExecutable() is { } executable ? GameInstall.FromExecutable(executable) : null)
            ?? GameInstall.FromSetting(setting())
            ?? GameInstall.FromSetting(defaultFolder);
    }

    /// <summary>
    /// Builds and writes the store for <paramref name="install"/>'s channel, and prints one line. Exits 0 when the
    /// store is written, 1 when the extraction fails and the store stays as it was, and 2 when the folder holds no
    /// <c>Data.p4k</c>.
    /// </summary>
    internal static int Update(GameInstall install, string appFolder, TimeProvider time, TextWriter output)
    {
        if (!File.Exists(Path.Combine(install.Folder, PlacesExtraction.ArchiveName)))
        {
            output.WriteLine($"No {PlacesExtraction.ArchiveName} in the game's {install.Channel} folder: give the channel's folder with {GameFolderName}.");
            return AppCommands.WrongArguments;
        }

        var started = time.GetTimestamp();
        try
        {
            var result = PlacesExtraction.Run(install, time.GetUtcNow());
            PlaceStoreFile.Write(PlaceStoreFile.PathFor(appFolder, install.Channel), result.Store);
            var store = result.Store;
            var seconds = time.GetElapsedTime(started).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
            output.WriteLine($"Wrote {store.Places.Count} places from {ConsoleText.Clean(store.Channel)}, {ConsoleText.Clean(store.Version)} (build {ConsoleText.Clean(store.Build)}) in {seconds} s{Unknown(result)}");
            return 0;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            output.WriteLine($"The places were not updated, and the store stays as it was: {ConsoleText.Clean(e.Message)}");
            return 1;
        }
    }

    /// <summary>
    /// Says, for each channel's store, its build and when it was built, and whether that matches the last build the
    /// channel's <c>Game.log</c> named. Exits 0, or 1 when a store can't be read.
    /// </summary>
    /// <param name="channelFolder">The game's folder for a channel.</param>
    internal static int Status(string appFolder, Func<string, string> channelFolder, TextWriter output)
    {
        var folder = Path.Combine(appFolder, PlaceStoreFile.FolderName);
        var stores = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json").Order(StringComparer.OrdinalIgnoreCase).ToList() : [];
        if (stores.Count == 0)
        {
            output.WriteLine($"No store of places yet: run quartermaster {UpdateCommand}.");
            return 0;
        }

        var exit = 0;
        foreach (var path in stores)
        {
            var channel = Path.GetFileNameWithoutExtension(path);
            PlaceStore store;
            try
            {
                store = PlaceStoreFile.Read(path);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                output.WriteLine($"{ConsoleText.Clean(channel)}: the store can't be read ({ConsoleText.Clean(e.Message)}): run quartermaster {UpdateCommand}.");
                exit = 1;
                continue;
            }

            var built = store.BuiltAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            var line = $"{ConsoleText.Clean(store.Channel)}: {ConsoleText.Clean(store.Version)} (build {ConsoleText.Clean(store.Build)}), built {built}";
            output.WriteLine(LastBuild(channelFolder(store.Channel)) switch
            {
                null => $"{line}; no Game.log names the game's build.",
                var build when build == store.Build => $"{line}; it matches the game's last build.",
                var build => $"{line}; the game's last build is {ConsoleText.Clean(build)}: run quartermaster {UpdateCommand}.",
            });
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
            return reader.ReadLine() is { } line && GameLogParser.Parse(line) is BuildNamedLine { Build: { } build } ? build : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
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

    private static string DefaultFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Roberts Space Industries", "StarCitizen", "LIVE");

    private static string? RunningExecutable() => new WindowsGameProcess().Find()?.ExecutablePath;

    private static string? SettingFolder(AppLog log) => new SettingsStore(Path.Combine(AppFolder.Path, SettingsStore.FileName), log).Load().GameFolder;

    /// <summary>A log to the console, as the other commands keep, never to the app's log.</summary>
    private static AppLog ConsoleLog() =>
        new(Console.Error, TimeProvider.System, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
}
