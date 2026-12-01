using System.Text.Json;
using System.Text.Json.Serialization;

namespace Quartermaster.Places;

/// <summary>
/// The store's file, one per channel: <c>places\&lt;CHANNEL&gt;.json</c> in the app's folder (docs/locations.md
/// "The Store"). It is written whole through a temporary file that then replaces it, so that a reader never sees
/// half a store, and a store of another format is refused.
/// </summary>
public static class PlaceStoreFile
{
    /// <summary>
    /// The folder of the stores, in the app's folder.
    /// </summary>
    public const string FolderName = "places";

    /// <summary>
    /// The store's path for <paramref name="channel"/> in the app's folder <paramref name="appFolder"/>.
    /// </summary>
    public static string PathFor(string appFolder, string channel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        if (channel.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || channel is "." or "..")
        {
            throw new ArgumentException($"A channel that can't name a file: {channel}", nameof(channel));
        }

        return Path.Combine(appFolder, FolderName, channel.ToUpperInvariant() + ".json");
    }

    /// <summary>
    /// Writes <paramref name="store"/> to <paramref name="path"/> through a temporary file in the same folder, flushed
    /// to disk before it replaces the old store, so that a crash leaves the old store or the new, never half of either.
    /// </summary>
    public static void Write(string path, PlaceStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        var temporary = Path.Combine(folder, $"{Path.GetFileName(path)}.{Path.GetRandomFileName()}.tmp");
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, store, PlaceStoreJsonContext.Default.PlaceStore);
                file.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>
    /// The store at <paramref name="path"/>.
    /// </summary>
    /// <exception cref="FileNotFoundException">There is no store.</exception>
    /// <exception cref="InvalidDataException">The store is of another format, or not a store.</exception>
    public static PlaceStore Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        try
        {
            var header = JsonSerializer.Deserialize(bytes, PlaceStoreJsonContext.Default.StoreHeader);
            if (header?.Format != PlaceStore.CurrentFormat)
            {
                throw new InvalidDataException($"A store of places of format {header?.Format}; the app reads format {PlaceStore.CurrentFormat}");
            }

            return JsonSerializer.Deserialize(bytes, PlaceStoreJsonContext.Default.PlaceStore)
                ?? throw new InvalidDataException("A store of places that holds nothing");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"A store of places that can't be read, at line {e.LineNumber}", e);
        }
    }
}

/// <summary>
/// Only the format of a store, read first, so that a store of another format is refused by its number.
/// </summary>
internal sealed record StoreHeader(int Format);

/// <summary>
/// The store's JSON, generated at build time so that no reflection is needed under NativeAOT. A null where the records
/// say there is none, as a list that is null, is a format error, so that it is refused rather than thrown by the index.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, UseStringEnumConverter = true, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(PlaceStore))]
[JsonSerializable(typeof(StoreHeader))]
internal sealed partial class PlaceStoreJsonContext : JsonSerializerContext;
