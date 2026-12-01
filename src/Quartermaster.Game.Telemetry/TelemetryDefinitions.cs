using System.Diagnostics;
using System.Globalization;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.Logging;

namespace Quartermaster.Game.Telemetry;

/// <summary>
/// The telemetry service's schema for one install, read out of its <c>StarCitizen.exe</c> and cached
/// (ADR 0004). The cache is a <c>FileDescriptorSet</c> per channel,
/// named with the exe's size and last-write time, so that the exe is read again only after a patch, and
/// so that <c>grpcurl -protoset</c> takes the file as it is.
/// </summary>
public sealed class TelemetryDefinitions
{
    /// <summary>The service's package.</summary>
    public const string Package = "sc.game.telemetry.v1";

    /// <summary>The service's full name.</summary>
    public const string ServiceName = Package + ".GameTelemetryService";

    private const string CacheExtension = ".protoset";

    private readonly string _cacheFolder;
    private readonly AppLog _log;

    /// <param name="cacheFolder">The folder the cache files are kept in, created when first written.</param>
    public TelemetryDefinitions(string cacheFolder, AppLog log)
    {
        _cacheFolder = cacheFolder;
        _log = log;
    }

    /// <summary>The path of the install's executable.</summary>
    public static string ExecutablePath(GameInstall install) =>
        Path.Combine(install.Folder, "Bin64", GameInstall.ExecutableName);

    /// <summary>
    /// The schema, read off the calling thread so that the dispatcher never waits on the exe
    /// (ADR 0004 "Consequences").
    /// </summary>
    public Task<TelemetryLoad> LoadAsync(GameInstall install, CancellationToken cancellationToken) =>
        Task.Run(() => Load(install, cancellationToken), cancellationToken);

    /// <summary>
    /// The schema, from the cache when it is the exe's, else from the exe, which is then cached. An exe
    /// that is missing or holds no descriptor gives an empty schema, in which every field is missing, so
    /// that telemetry's signals fall back to the other sources (ADR 0003).
    /// </summary>
    internal TelemetryLoad Load(GameInstall install, CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        var exe = new FileInfo(ExecutablePath(install));
        if (!exe.Exists)
        {
            _log.Warning($"The telemetry definitions can't be read: {exe.FullName} is missing");
            return new TelemetryLoad(ProtoSchema.Empty, TelemetrySource.None, null, timer.Elapsed);
        }

        var cachePath = Path.Combine(_cacheFolder, CacheName(install.Channel, exe));
        if (FromCache(cachePath) is { } cached)
        {
            _log.Debug($"The telemetry definitions come from the cache, {cached.Files.Count} files");
            return new TelemetryLoad(cached, TelemetrySource.Cache, cachePath, timer.Elapsed);
        }

        IReadOnlyList<byte[]> descriptors;
        try
        {
            using var stream = new FileStream(exe.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            descriptors = DescriptorSearch.Find(stream, cancellationToken);
        }
        catch (IOException e)
        {
            _log.Warning($"The telemetry definitions can't be read from {exe.FullName}: {AppLog.Describe(e)}");
            return new TelemetryLoad(ProtoSchema.Empty, TelemetrySource.None, null, timer.Elapsed);
        }
        catch (UnauthorizedAccessException e)
        {
            _log.Warning($"The telemetry definitions can't be read from {exe.FullName}: {AppLog.Describe(e)}");
            return new TelemetryLoad(ProtoSchema.Empty, TelemetrySource.None, null, timer.Elapsed);
        }

        var schema = new ProtoSchema(descriptors.Select(bytes => DescriptorDecoder.DecodeFile(bytes)));
        if (schema.Service(ServiceName) is null)
        {
            _log.Info($"The game ({install.Channel}) has no telemetry definitions, so telemetry is not available");
        }
        else
        {
            _log.Info($"The telemetry definitions were read from the game ({install.Channel}) in {timer.ElapsedMilliseconds} ms");
        }

        var written = Save(cachePath, install.Channel, descriptors);
        return new TelemetryLoad(schema, TelemetrySource.Executable, written ? cachePath : null, timer.Elapsed);
    }

    /// <summary>
    /// The cache file's name: the channel, the exe's size and its last-write time in UTC ticks, so that a
    /// patch, which changes either, misses the cache.
    /// </summary>
    internal static string CacheName(string channel, FileInfo exe) =>
        string.Create(CultureInfo.InvariantCulture, $"telemetry-{channel}-{exe.Length}-{exe.LastWriteTimeUtc.Ticks}{CacheExtension}");

    /// <summary>
    /// The cached schema; null when there is none, it can't be read, or it lacks the service, as a file a power cut
    /// left empty would, so that the exe is read again rather than telemetry left off until the next patch.
    /// </summary>
    private ProtoSchema? FromCache(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var schema = new ProtoSchema(DescriptorDecoder.DecodeSet(File.ReadAllBytes(path)));
            if (schema.Service(ServiceName) is null)
            {
                _log.Info("The cached telemetry definitions lack the service, so the game's are read again");
                return null;
            }

            return schema;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _log.Warning($"The cached telemetry definitions can't be read, so the game's are read again: {AppLog.Describe(e)}");
            return null;
        }
    }

    /// <summary>
    /// Writes the cache, through a temporary file that is flushed to disk before the move, as the settings
    /// and the ledger are, so that neither a half-written file nor, after a power cut, an empty one is
    /// read, and deletes the channel's older ones. False when it can't be written, which costs only a read
    /// of the exe at the next start.
    /// </summary>
    private bool Save(string path, string channel, IReadOnlyList<byte[]> descriptors)
    {
        try
        {
            Directory.CreateDirectory(_cacheFolder);
            var temporary = path + ".tmp";
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(DescriptorDecoder.EncodeSet(descriptors));
                file.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
            foreach (var old in Directory.EnumerateFiles(_cacheFolder, $"telemetry-{channel}-*{CacheExtension}"))
            {
                if (!string.Equals(Path.GetFullPath(old), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(old);
                }
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Warning($"The telemetry definitions can't be cached: {AppLog.Describe(e)}");
            return false;
        }
    }
}

/// <summary>Where a schema came from.</summary>
public enum TelemetrySource
{
    /// <summary>Nowhere: the exe is missing or can't be read.</summary>
    None,

    /// <summary>The cache, since the exe has not changed.</summary>
    Cache,

    /// <summary>The exe, read in full.</summary>
    Executable,
}

/// <summary>A loaded schema, with where it came from, the cache file that holds it, and how long it took.</summary>
/// <param name="CachePath">The cache file; null when none was read or written.</param>
public sealed record TelemetryLoad(ProtoSchema Schema, TelemetrySource Source, string? CachePath, TimeSpan Elapsed);
