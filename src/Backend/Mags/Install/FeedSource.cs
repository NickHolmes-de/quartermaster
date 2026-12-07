using System.Globalization;
using System.Text;
using Velopack;
using Velopack.Logging;
using Velopack.Sources;

namespace Mags.Install;

/// <summary>
/// The update source Velopack's <see cref="UpdateManager"/> reads, built from the setting <c>updateFeed</c> alone
/// (INSTALL-6), in place of Velopack's <see cref="SimpleFileSource"/> and <see cref="SimpleWebSource"/>. It reads the
/// feed's file up to <see cref="FeedFileLimit"/> (INSTALL-8), never falls back to hashing every package in a folder, and
/// passes Velopack only the entries <see cref="UpdateChecks.IsAcceptable"/> takes, so that an entry with no SHA-256,
/// of another pack ID, or with a file name that leaves the feed is never downloaded. A request to an address carries
/// what Velopack's own does, the pack ID, the installed version and the platform, and nothing else (INSTALL-13).
/// </summary>
internal sealed class FeedSource(UpdateFeed feed, FeedDownloader downloader, string packId, SemanticVersion installed, CancellationToken cancellation)
    : IUpdateSource
{
    /// <summary>The most bytes of the feed's file read: its entries are a few hundred bytes each.</summary>
    public const int FeedFileLimit = 1024 * 1024;

    /// <summary>The query's fields, all that a request to a feed carries beyond its own address.</summary>
    public static readonly IReadOnlyList<string> QueryFields = ["arch", "os", "rid", "id", "localVersion"];

    /// <summary>How many of the feed's entries the app refused at the last read.</summary>
    public int Refused { get; private set; }

    /// <inheritdoc/>
    public async Task<VelopackAssetFeed> GetReleaseFeed(
        IVelopackLogger logger,
        string? appId,
        string channel,
        Guid? stagingId = null,
        VelopackAsset? latestLocalRelease = null)
    {
        var name = $"releases.{channel}.json";
        var bytes = feed switch
        {
            FolderFeed folder => await ReadFileAsync(Path.Combine(folder.Folder, name), FeedFileLimit),
            WebFeed web => await downloader.ReadAsync(AddQuery(Under(web.Address, name)), FeedFileLimit, cancellation),
            _ => throw new UpdateRefusedException("No feed the app takes is set"),
        };

        var all = VelopackAssetFeed.FromJson(Encoding.UTF8.GetString(bytes)).Assets ?? [];
        var kept = all.Where(entry => entry is not null && UpdateChecks.IsAcceptable(entry, packId)).ToArray();
        Refused = all.Length - kept.Length;
        return new VelopackAssetFeed { Assets = kept };
    }

    /// <inheritdoc/>
    public async Task DownloadReleaseEntry(
        IVelopackLogger logger,
        VelopackAsset releaseEntry,
        string localFile,
        Action<int> progress,
        CancellationToken cancelToken = default)
    {
        ArgumentNullException.ThrowIfNull(releaseEntry);
        ArgumentNullException.ThrowIfNull(progress);
        if (releaseEntry.FileName is not { } name || !UpdateChecks.IsPlainFileName(name))
        {
            throw new UpdateRefusedException("A feed entry's file name leaves the feed");
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, cancelToken);
        switch (feed)
        {
            case FolderFeed folder:
                await CopyFileAsync(Path.Combine(folder.Folder, name), localFile, releaseEntry.Size, linked.Token);
                break;
            case WebFeed web:
                await downloader.DownloadAsync(Under(web.Address, name), localFile, releaseEntry.Size, linked.Token);
                break;
            default:
                throw new UpdateRefusedException("No feed the app takes is set");
        }

        progress(100);
    }

    /// <summary>The address of <paramref name="name"/> in the feed's folder, keeping the feed's own query.</summary>
    private static Uri Under(Uri feedAddress, string name)
    {
        var builder = new UriBuilder(feedAddress);
        if (!builder.Path.EndsWith('/'))
        {
            builder.Path += "/";
        }

        builder.Path += Uri.EscapeDataString(name);
        return builder.Uri;
    }

    /// <summary>The address with <see cref="QueryFields"/> added, as Velopack's own source sends them.</summary>
    private Uri AddQuery(Uri address)
    {
        string[] values =
        [
            VelopackRuntimeInfo.SystemArch.ToString(),
            VelopackRuntimeInfo.GetOsShortName(VelopackRuntimeInfo.SystemOs),
            VelopackRuntimeInfo.SystemRid,
            packId,
            installed.ToNormalizedString(),
        ];

        var query = new StringBuilder(address.Query.TrimStart('?'));
        for (var i = 0; i < QueryFields.Count; i++)
        {
            query.Append(query.Length > 0 ? "&" : string.Empty)
                .Append(CultureInfo.InvariantCulture, $"{QueryFields[i]}={Uri.EscapeDataString(values[i])}");
        }

        return new UriBuilder(address) { Query = query.ToString() }.Uri;
    }

    /// <summary>A file of the feed's folder, refused when it is longer than <paramref name="limit"/> bytes.</summary>
    private async Task<byte[]> ReadFileAsync(string path, int limit)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        if (stream.Length > limit)
        {
            throw new UpdateRefusedException("The feed's file is larger than its bound");
        }

        var bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes, cancellation);
        return bytes;
    }

    /// <summary>
    /// Copies a package from the feed's folder, never more than <paramref name="size"/> bytes: a longer one is refused,
    /// and what was written deleted, as it is on any failure.
    /// </summary>
    private static async Task CopyFileAsync(string source, string target, long size, CancellationToken cancellation)
    {
        var done = false;
        try
        {
            await using var from = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
            if (from.Length > size)
            {
                throw new UpdateRefusedException("A package is larger than its entry in the feed");
            }

            await using (var to = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                await FeedDownloader.CopyAsync(from, to, size, "A package is larger than its entry in the feed", cancellation);
                to.Flush(flushToDisk: true);
            }

            done = true;
        }
        finally
        {
            if (!done)
            {
                FeedDownloader.Delete(target);
            }
        }
    }
}
