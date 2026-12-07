using System.Net;
using System.Web;
using Mags.Install;
using Mags.Logging;

namespace Mags.Tests.Install;

public sealed class UpdaterTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly UpdateTestFeed _feed = new();
    private readonly FakeFeedHost _host = new();
    private readonly Updater _updater;

    public UpdaterTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null) { DebugEnabled = true };
        _updater = new Updater(_feed.Locator, _host, _log);
    }

    public void Dispose()
    {
        _updater.Dispose();
        _log.Dispose();
        _feed.Dispose();
    }

    [Fact]
    public async Task Look_NoSetting_LooksNowhere()
    {
        Assert.Equal(UpdateLook.NoFeed, await _updater.Look(null));

        Assert.Empty(_host.Requests);
        Assert.Null(_updater.Note);
    }

    [Fact]
    public async Task Look_AnAddressOverHttp_RefusedWithNoRequestAndTheTrayTold()
    {
        Assert.Equal(UpdateLook.FeedRefused, await _updater.Look("http://feed.example/mags/"));

        Assert.Empty(_host.Requests);
        Assert.Equal(UpdateFeed.NotHttpsNote, _updater.Note);
    }

    [Fact]
    public async Task Look_AFolderWithANewerRelease_DownloadsAndChecksIt()
    {
        var package = UpdateTestFeed.Bytes(4096);
        _feed.WriteFolder(new FeedEntry("0.4.2", package));

        Assert.Equal(UpdateLook.Downloaded, await _updater.Look(_feed.Folder));

        Assert.Equal("0.4.2", _updater.Downloaded?.Version.ToString());
        Assert.Equal(["MagsApp-0.4.2-full.nupkg"], _feed.PackageFiles());
        Assert.Equal(package, await File.ReadAllBytesAsync(Path.Combine(_feed.Packages, "MagsApp-0.4.2-full.nupkg"), CancellationToken.None));
    }

    [Fact]
    public async Task Look_AnAddressWithANewerRelease_DownloadsItWithNoExtraField()
    {
        UpdateTestFeed.Serve(_host, new FeedEntry("0.4.2", UpdateTestFeed.Bytes(4096)));

        Assert.Equal(UpdateLook.Downloaded, await _updater.Look(UpdateTestFeed.Address));

        var requests = _host.Requests;
        Assert.Equal(2, requests.Count);
        Assert.All(requests, request => Assert.Empty(request.Headers));
        var query = HttpUtility.ParseQueryString(requests[0].RequestUri!.Query);
        Assert.Equal(FeedSource.QueryFields.Order(), query.AllKeys.Order()!);
        Assert.Equal("MagsApp", query["id"]);
        Assert.Equal("0.4.1", query["localVersion"]);
        Assert.Equal(string.Empty, requests[1].RequestUri!.Query);
    }

    [Fact]
    public async Task Look_AnEntryWithNoSha256_RefusedWithNothingKept()
    {
        _feed.WriteFolder(new FeedEntry("0.4.2", UpdateTestFeed.Bytes(4096)) { Sha256 = "" });

        Assert.Equal(UpdateLook.UpToDate, await _updater.Look(_feed.Folder));

        Assert.Empty(_feed.PackageFiles());
        Assert.Null(_updater.Downloaded);
    }

    [Fact]
    public async Task Look_APackageThatDiffers_RefusedWithNothingKept()
    {
        _feed.WriteFolder(new FeedEntry("0.4.2", UpdateTestFeed.Bytes(4096)) { Sha256 = new FeedEntry("0.4.2", UpdateTestFeed.Bytes(4096, seed: 2)).Sha256 });

        Assert.Equal(UpdateLook.Refused, await _updater.Look(_feed.Folder));

        Assert.Empty(_feed.PackageFiles());
        Assert.Null(_updater.Downloaded);
    }

    [Fact]
    public async Task Look_APackageAlreadyThereThatDiffers_RefusedAndDeleted()
    {
        _feed.WriteFolder(new FeedEntry("0.4.2", UpdateTestFeed.Bytes(4096)));
        await File.WriteAllBytesAsync(Path.Combine(_feed.Packages, "MagsApp-0.4.2-full.nupkg"), UpdateTestFeed.Bytes(4096, seed: 2), CancellationToken.None);

        Assert.Equal(UpdateLook.Refused, await _updater.Look(_feed.Folder));

        Assert.Empty(_feed.PackageFiles());
    }

    [Theory]
    [InlineData("0.4.0")]
    [InlineData("0.4.1")]
    public async Task Look_AnOlderOrTheSameVersion_NothingDownloaded(string version)
    {
        _feed.WriteFolder(new FeedEntry(version, UpdateTestFeed.Bytes(4096)));

        Assert.Equal(UpdateLook.UpToDate, await _updater.Look(_feed.Folder));

        Assert.Empty(_feed.PackageFiles());
    }

    [Fact]
    public async Task Look_AnotherPackId_RefusedWithNothingKept()
    {
        _feed.WriteFolder(new FeedEntry("0.4.2", UpdateTestFeed.Bytes(4096), PackId: "OtherApp"));

        Assert.Equal(UpdateLook.UpToDate, await _updater.Look(_feed.Folder));

        Assert.Empty(_feed.PackageFiles());
    }

    [Fact]
    public async Task Look_AFileNameThatLeavesTheFeed_RefusedWithNothingKept()
    {
        var package = UpdateTestFeed.Bytes(4096);
        await File.WriteAllBytesAsync(Path.Combine(_feed.Root, "MagsApp-0.4.2-full.nupkg"), package, CancellationToken.None);
        await File.WriteAllBytesAsync(
            Path.Combine(_feed.Folder, "releases.win.json"),
            UpdateTestFeed.FeedFile(new FeedEntry("0.4.2", package) { FileName = @"..\\MagsApp-0.4.2-full.nupkg" }),
            CancellationToken.None);

        Assert.Equal(UpdateLook.UpToDate, await _updater.Look(_feed.Folder));

        Assert.Empty(_feed.PackageFiles());
    }

    [Fact]
    public async Task Look_AFeedFileOverItsBound_Refused()
    {
        await File.WriteAllBytesAsync(Path.Combine(_feed.Folder, "releases.win.json"), new byte[FeedSource.FeedFileLimit + 1], CancellationToken.None);

        Assert.Equal(UpdateLook.Refused, await _updater.Look(_feed.Folder));
    }

    [Fact]
    public async Task Look_AnAddressWhoseFeedFileIsOverItsBound_Refused()
    {
        _host.UnknownLength = true;
        _host.Files[new Uri(UpdateTestFeed.Address).AbsolutePath + "releases.win.json"] = new byte[FeedSource.FeedFileLimit + 1];

        Assert.Equal(UpdateLook.Refused, await _updater.Look(UpdateTestFeed.Address));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Look_APackageOverItsSize_RefusedWithNothingKept(bool fromAnAddress)
    {
        var entry = new FeedEntry("0.4.2", UpdateTestFeed.Bytes(4096)) { Size = 4000 };
        _feed.WriteFolder(entry);
        UpdateTestFeed.Serve(_host, entry);

        Assert.Equal(UpdateLook.Refused, await _updater.Look(fromAnAddress ? UpdateTestFeed.Address : _feed.Folder));

        Assert.Empty(_feed.PackageFiles());
    }

    [Fact]
    public async Task Look_AFailure_NotTriedAgain()
    {
        _host.Answer = _ => Task.FromResult<HttpResponseMessage?>(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        Assert.Equal(UpdateLook.Failed, await _updater.Look(UpdateTestFeed.Address));

        Assert.Single(_host.Requests);
    }

    [Fact]
    public async Task Look_WhileOneRuns_StartsNone_AndCancelStopsIt()
    {
        _host.Held = true;
        var first = _updater.Look(UpdateTestFeed.Address);
        await _host.Asked.Task.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None);

        Assert.Equal(UpdateLook.Busy, await _updater.Look(UpdateTestFeed.Address));
        _updater.Cancel();

        Assert.Equal(UpdateLook.Stopped, await first.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None));
        Assert.Single(_host.Requests);
    }

    [Fact]
    public async Task Look_AfterEnd_StartsNone()
    {
        _updater.End();

        Assert.Equal(UpdateLook.Busy, await _updater.Look(UpdateTestFeed.Address));

        Assert.Empty(_host.Requests);
    }

    [Fact]
    public async Task Look_OutsideAnInstall_LooksNowhere()
    {
        using var updater = new Updater(
            new InstalledLocator(Path.Combine(_feed.Folder, "Mags.exe"), new Velopack.Locators.DefaultProcessImpl(Velopack.Logging.NullVelopackLogger.Instance)),
            _host,
            _log);

        Assert.Equal(UpdateLook.NotInstalled, await updater.Look(UpdateTestFeed.Address));

        Assert.Empty(_host.Requests);
    }

    [Fact]
    public async Task Look_ThePathsOfTheFeedAndTheInstall_ReachNoLog()
    {
        var entry = new FeedEntry("0.4.2", UpdateTestFeed.Bytes(4096));
        var differs = new FeedEntry("0.4.3", UpdateTestFeed.Bytes(4096, seed: 2)) { Sha256 = entry.Sha256 };

        // A missing folder, a package that differs, a host that fails, and one download from each feed.
        Assert.Equal(UpdateLook.Failed, await _updater.Look(_feed.Folder));
        _feed.WriteFolder(entry, differs);
        Assert.Equal(UpdateLook.Refused, await _updater.Look(_feed.Folder));
        _feed.WriteFolder(entry);
        Assert.Equal(UpdateLook.Downloaded, await _updater.Look(_feed.Folder));
        File.Delete(Path.Combine(_feed.Packages, entry.FileName));
        Assert.Equal(UpdateLook.Failed, await _updater.Look(UpdateTestFeed.Address));
        UpdateTestFeed.Serve(_host, entry);
        Assert.Equal(UpdateLook.Downloaded, await _updater.Look(UpdateTestFeed.Address));

        // The apply, which names the install's paths to Velopack's updater.
        var target = await _updater.ReadyApplyAsync(CancellationToken.None);
        Assert.NotNull(target);
        Assert.True(_updater.StartApply(target));

        var log = _logText.ToString();
        Assert.NotEmpty(log);
        Assert.DoesNotContain(UpdateTestFeed.Marker, log, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ReadyApplyAsync_NothingDownloaded_IsNull() =>
        Assert.Null(await _updater.ReadyApplyAsync(CancellationToken.None));

    [Fact]
    public async Task ReadyApplyAsync_ThePackageUnchanged_GivesItAndHoldsLooksOff()
    {
        _feed.WriteFolder(new FeedEntry("0.4.2", UpdateTestFeed.Bytes(4096)));
        Assert.Equal(UpdateLook.Downloaded, await _updater.Look(_feed.Folder));

        var target = await _updater.ReadyApplyAsync(CancellationToken.None);

        Assert.Equal("0.4.2", target?.Version.ToString());
        Assert.Equal(UpdateLook.Busy, await _updater.Look(_feed.Folder));

        // Given up, the apply lets looks start again, and the update is still offered.
        _updater.CancelApply();
        Assert.Equal(UpdateLook.Downloaded, await _updater.Look(_feed.Folder));
        Assert.NotNull(_updater.Downloaded);
    }

    [Fact]
    public async Task ReadyApplyAsync_ThePackageChangedSinceItsDownload_DeletesAndForgetsIt()
    {
        var entry = new FeedEntry("0.4.2", UpdateTestFeed.Bytes(4096));
        _feed.WriteFolder(entry);
        Assert.Equal(UpdateLook.Downloaded, await _updater.Look(_feed.Folder));
        await File.WriteAllBytesAsync(Path.Combine(_feed.Packages, entry.FileName), UpdateTestFeed.Bytes(4096, seed: 2), CancellationToken.None);

        Assert.Null(await _updater.ReadyApplyAsync(CancellationToken.None));

        Assert.Null(_updater.Downloaded);
        Assert.Empty(_feed.PackageFiles());
        Assert.Contains("The update downloaded was refused before its apply", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StartApply_StartsVelopacksUpdaterToWaitForThisProcessAndRestart()
    {
        var entry = new FeedEntry("0.4.2", UpdateTestFeed.Bytes(4096));
        _feed.WriteFolder(entry);
        Assert.Equal(UpdateLook.Downloaded, await _updater.Look(_feed.Folder));
        var target = await _updater.ReadyApplyAsync(CancellationToken.None);

        Assert.True(_updater.StartApply(target!));

        var (path, arguments) = Assert.Single(_feed.Process.Started);
        Assert.Equal(Path.Combine(_feed.Root, "install", "Update.exe"), path);
        Assert.Contains("apply", arguments);
        Assert.Contains(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), arguments);
        Assert.Contains(Path.Combine(_feed.Packages, entry.FileName), arguments);
        Assert.Equal(UpdateLook.Busy, await _updater.Look(_feed.Folder));
    }

    [Fact]
    public async Task StartApply_TheUpdaterCantStart_LogsItAndLetsLooksStartAgain()
    {
        _feed.WriteFolder(new FeedEntry("0.4.2", UpdateTestFeed.Bytes(4096)));
        Assert.Equal(UpdateLook.Downloaded, await _updater.Look(_feed.Folder));
        var target = await _updater.ReadyApplyAsync(CancellationToken.None);
        _feed.Process.FailToStart = true;

        Assert.False(_updater.StartApply(target!));

        Assert.Contains("The update could not be applied: Win32Exception", _logText.ToString(), StringComparison.Ordinal);
        Assert.Equal(UpdateLook.Downloaded, await _updater.Look(_feed.Folder));
    }
}
