using Mags.Install;
using Velopack;

namespace Mags.Tests.Install;

public sealed class CheckedUpdateManagerTests : IDisposable
{
    private readonly UpdateTestFeed _feed = new();
    private readonly FakeFeedHost _host = new();
    private readonly FeedDownloader _downloader;
    private readonly FeedEntry _full = new("0.4.2", UpdateTestFeed.Bytes(4096));
    private readonly FeedEntry _delta = new("0.4.2", UpdateTestFeed.Bytes(100, seed: 3), "Delta");

    public CheckedUpdateManagerTests()
    {
        _downloader = new FeedDownloader(_host);
        _feed.InstallFullPackage("0.4.1");
    }

    public void Dispose()
    {
        _downloader.Dispose();
        _feed.Dispose();
    }

    [Fact]
    public async Task DownloadUpdatesAsync_ADeltaThatDiffers_RefusedAndTheFullPackageDownloaded()
    {
        UpdateTestFeed.Serve(_host, _full, _delta with { Sha256 = _full.Sha256 });
        var manager = Manager();

        var update = await CheckAsync(manager);
        await manager.DownloadUpdatesAsync(update, progress: null, CancellationToken.None);

        Assert.Contains(_host.Requests, request => request.RequestUri!.AbsolutePath.EndsWith(_delta.FileName, StringComparison.Ordinal));
        Assert.Equal([_full.FileName], _feed.PackageFiles());
        Assert.Equal(_full.Package, await File.ReadAllBytesAsync(Path.Combine(_feed.Packages, _full.FileName), CancellationToken.None));
    }

    [Fact]
    public async Task DownloadUpdatesAsync_APackageRebuiltThatDiffers_RefusedAndTheFullPackageDownloaded()
    {
        UpdateTestFeed.Serve(_host, _full, _delta);
        var manager = Manager(rebuildTo: UpdateTestFeed.Bytes(4096, seed: 9));

        var update = await CheckAsync(manager);
        await manager.DownloadUpdatesAsync(update, progress: null, CancellationToken.None);

        Assert.Contains(_host.Requests, request => request.RequestUri!.AbsolutePath.EndsWith(_full.FileName, StringComparison.Ordinal));
        Assert.Equal([_full.FileName], _feed.PackageFiles());
        Assert.Equal(_full.Package, await File.ReadAllBytesAsync(Path.Combine(_feed.Packages, _full.FileName), CancellationToken.None));
    }

    [Fact]
    public async Task DownloadUpdatesAsync_APackageRebuiltThatMatches_KeptWithNoFullDownload()
    {
        UpdateTestFeed.Serve(_host, _full, _delta);
        var manager = Manager(rebuildTo: _full.Package);

        var update = await CheckAsync(manager);
        await manager.DownloadUpdatesAsync(update, progress: null, CancellationToken.None);

        Assert.DoesNotContain(_host.Requests, request => request.RequestUri!.AbsolutePath.EndsWith(_full.FileName, StringComparison.Ordinal));
        Assert.Equal([_full.FileName], _feed.PackageFiles());
    }

    [Fact]
    public async Task DownloadUpdatesAsync_ARebuiltAndAFullPackageThatDiffer_RefusedWithNothingKept()
    {
        UpdateTestFeed.Serve(_host, _full with { Sha256 = _delta.Sha256 }, _delta);
        var manager = Manager(rebuildTo: UpdateTestFeed.Bytes(4096, seed: 9));

        var update = await CheckAsync(manager);
        await Assert.ThrowsAsync<UpdateRefusedException>(() => manager.DownloadUpdatesAsync(update, progress: null, CancellationToken.None));

        Assert.DoesNotContain(_feed.PackageFiles(), name => name.Contains("0.4.2", StringComparison.Ordinal));
    }

    /// <summary>Checks the feed, which must offer the deltas from the installed package.</summary>
    private static async Task<UpdateInfo> CheckAsync(CheckedUpdateManager manager)
    {
        var update = await manager.CheckForUpdatesAsync();
        Assert.NotNull(update);
        Assert.Single(update.DeltasToTarget);
        return update;
    }

    /// <summary>A manager over the made-up host, whose rebuild from deltas writes <paramref name="rebuildTo"/>; Velopack's own when null.</summary>
    private CheckedUpdateManager Manager(byte[]? rebuildTo = null) => new(
        new FeedSource(new WebFeed(new Uri(UpdateTestFeed.Address)), _downloader, "MagsApp", SemanticVersion.Parse("0.4.1"), CancellationToken.None),
        _feed.Locator,
        CancellationToken.None,
        rebuildTo is null ? null : (_, target, _, cancellation) => File.WriteAllBytesAsync(target, rebuildTo, cancellation));
}
