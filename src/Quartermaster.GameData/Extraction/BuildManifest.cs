using System.Text.Json;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// What a channel's <c>build_manifest.id</c> says of its build: the branch, the version, and
/// <c>RequestedP4ChangeNum</c>, the number <c>Game.log</c>'s first line names as <c>Build(&lt;n&gt;)</c>
/// (docs/locations.md "What Is Read").
/// </summary>
internal sealed record BuildManifest(string Branch, string Version, string Build)
{
    /// <summary>
    /// The file's name in the channel's folder.
    /// </summary>
    public const string FileName = "build_manifest.id";

    /// <summary>
    /// The manifest in <paramref name="channelFolder"/>.
    /// </summary>
    /// <exception cref="FileNotFoundException">The folder holds no manifest.</exception>
    /// <exception cref="InvalidDataException">The manifest lacks one of the three, or is not JSON.</exception>
    public static BuildManifest Read(string channelFolder)
    {
        var path = Path.Combine(channelFolder, FileName);
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            using var document = JsonDocument.Parse(file);
            var data = document.RootElement.GetProperty("Data");
            return new BuildManifest(Text(data, "Branch"), Text(data, "Version"), Text(data, "RequestedP4ChangeNum"));
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException($"The game's {FileName} can't be read: {error.GetType().Name}", error);
        }
    }

    private static string Text(JsonElement data, string name) =>
        data.GetProperty(name).GetString() is { Length: > 0 } text
            ? text
            : throw new InvalidDataException($"The game's {FileName} gives no {name}");
}
