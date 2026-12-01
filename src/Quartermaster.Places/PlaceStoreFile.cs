using System.Text.Json;
using System.Text.Json.Serialization;
using Quartermaster.Game;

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
    /// The stores' files in the app's folder <paramref name="appFolder"/>, LIVE's first and then by channel, so that
    /// a reader that takes the first store to know a name takes LIVE's. None when the folder is missing or can't be
    /// listed.
    /// </summary>
    public static IReadOnlyList<string> Paths(string appFolder)
    {
        var folder = Path.Combine(appFolder, FolderName);
        try
        {
            return Directory.Exists(folder)
                ? [.. Directory.GetFiles(folder, "*.json")
                    .OrderBy(f => Path.GetFileNameWithoutExtension(f).Equals(GameInstall.Live, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)]
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Whether <paramref name="store"/> is from another build than <paramref name="gameBuild"/>, the one the game's
    /// <c>Game.log</c> named; false while the game's build is not known (docs/locations.md "Knowing When to Update").
    /// </summary>
    public static bool Stale(PlaceStore store, string? gameBuild)
    {
        ArgumentNullException.ThrowIfNull(store);
        return gameBuild is not null && gameBuild != store.Build;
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
            if (FormatOf(bytes) is { } format && format != PlaceStore.CurrentFormat)
            {
                throw new InvalidDataException($"A store of places of format {format}; the app reads format {PlaceStore.CurrentFormat}");
            }

            return JsonSerializer.Deserialize(bytes, PlaceStoreJsonContext.Default.PlaceStore)
                ?? throw new InvalidDataException("A store of places that holds nothing");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"A store of places that can't be read, at line {e.LineNumber}", e);
        }
    }

    /// <summary>
    /// The store's <c>format</c>, read first and alone, so that a store of another format is refused by its number
    /// without being parsed; the reader stops there, and the writer puts it first. Null when the top-level object
    /// gives none as a whole number, which the deserialisation then refuses.
    /// </summary>
    private static int? FormatOf(ReadOnlySpan<byte> bytes)
    {
        var reader = new Utf8JsonReader(bytes);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            return null;
        }

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var isFormat = reader.ValueTextEquals("format"u8);
            reader.Read();
            if (isFormat)
            {
                return reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var format) ? format : null;
            }

            reader.Skip();
        }

        return null;
    }
}

/// <summary>
/// The store's JSON, generated at build time so that no reflection is needed under NativeAOT. A null where the records
/// say there is none, as a list that is null, is a format error, so that it is refused rather than thrown by the index.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, UseStringEnumConverter = true, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(PlaceStore))]
internal sealed partial class PlaceStoreJsonContext : JsonSerializerContext;
