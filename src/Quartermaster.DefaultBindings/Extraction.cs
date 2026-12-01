using System.Text;
using System.Text.Json;
using Quartermaster.DefaultBindings.Profile;
using Quartermaster.DefaultBindings.Table;
using Quartermaster.GameData.Archive;
using Quartermaster.GameData.Extraction;

namespace Quartermaster.DefaultBindings;

/// <summary>
/// The tool's one command: reads a channel's default profile and English text out of its <c>Data.p4k</c>,
/// and writes the app's actions table (docs/bindings.md "The Tool"). It only reads the game's folder.
/// </summary>
internal static class Extraction
{
    /// <summary>
    /// The default profile's path in the archive.
    /// </summary>
    public const string ProfileEntry = @"Data\Libs\Config\defaultProfile.xml";

    /// <summary>
    /// The English text's path in the archive, which gives the actions their names.
    /// </summary>
    public const string LabelsEntry = @"Data\Localization\english\global.ini";

    /// <summary>
    /// Writes the table for the channel in <paramref name="channelFolder"/> to <paramref name="tableFile"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The table file is in the game's folder.</exception>
    /// <exception cref="InvalidDataException">The archive holds no default profile.</exception>
    public static ExtractionResult Run(string channelFolder, string tableFile)
    {
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(channelFolder));
        var table = Path.GetFullPath(tableFile);
        if (table.Length > folder.Length
            && table.AsSpan(0, folder.Length).Equals(folder, StringComparison.OrdinalIgnoreCase)
            && table[folder.Length] == Path.DirectorySeparatorChar)
        {
            throw new ArgumentException($"The table file {table} is in the game's folder, which the tool never writes to");
        }

        var build = ReadBuild(folder);
        using var archive = P4kArchive.Open(Path.Combine(folder, P4kArchive.FileName));
        var entries = archive.Find([ProfileEntry, LabelsEntry]);
        if (!entries.TryGetValue(ProfileEntry, out var profileEntry))
        {
            throw new InvalidDataException($"The archive holds no {ProfileEntry}");
        }

        var labels = entries.TryGetValue(LabelsEntry, out var labelsEntry)
            ? Labels.Parse(archive.Read(labelsEntry))
            : Labels.Empty;
        var actions = DefaultProfile.Read(CryXml.Read(archive.Read(profileEntry)), labels);

        Directory.CreateDirectory(Path.GetDirectoryName(table)!);
        File.WriteAllText(table, TableWriter.Write(actions, build), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return new ExtractionResult(actions.Count, build, labelsEntry is not null);
    }

    /// <summary>
    /// The channel and the build its <c>build_manifest.id</c> names, such as
    /// <c>LIVE, sc-alpha-4.10.0, 4.10.201.48085</c>; the channel alone when the file is missing or unreadable.
    /// </summary>
    public static string ReadBuild(string channelFolder)
    {
        var channel = Path.GetFileName(Path.TrimEndingDirectorySeparator(channelFolder)).ToUpperInvariant();
        var manifest = Path.Combine(channelFolder, BuildManifest.FileName);
        if (!File.Exists(manifest))
        {
            return channel;
        }

        try
        {
            // Parsed from the file's UTF-8, as BuildManifest reads it, with no string of the whole.
            using var file = new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var document = JsonDocument.Parse(file);
            var data = document.RootElement.GetProperty("Data");
            return $"{channel}, {data.GetProperty("Branch").GetString()}, {data.GetProperty("Version").GetString()}";
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return channel;
        }
    }
}
