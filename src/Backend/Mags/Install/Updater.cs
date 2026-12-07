using Mags.Logging;
using Velopack;
using Velopack.Locators;

namespace Mags.Install;

/// <summary>How a look for an update ended.</summary>
internal enum UpdateLook
{
    /// <summary>No feed is set, so nothing was looked for.</summary>
    NoFeed,

    /// <summary>The feed set is refused, with no request made, and the tray says so.</summary>
    FeedRefused,

    /// <summary>The app runs from outside an install, so nothing was looked for.</summary>
    NotInstalled,

    /// <summary>The feed lists no release above the installed one that the app takes.</summary>
    UpToDate,

    /// <summary>An update was downloaded and checked, and waits to be applied.</summary>
    Downloaded,

    /// <summary>An update was refused, and nothing of it kept.</summary>
    Refused,

    /// <summary>The feed or the download failed.</summary>
    Failed,

    /// <summary>The look was stopped, as the game started or the app is stopping.</summary>
    Stopped,

    /// <summary>A look was already running, so none was started.</summary>
    Busy,
}

/// <summary>
/// Looks for an update at the feed the settings name, and downloads it in the background (ADR 0045, docs/app.md
/// "Updates"), only when the background app asks: at its start and each time the game stops, never during play, and
/// never again for a failure until the next (INSTALL-8). The log holds no feed path or address and no install path, and a
/// Velopack exception by its type (INSTALL-12). Applying the update is not this class's.
/// </summary>
internal sealed class Updater(IVelopackLocator locator, HttpMessageHandler handler, AppLog log) : IDisposable
{
    /// <summary>How long <see cref="Dispose"/> waits for a look it stopped to end, before the downloader goes.</summary>
    public static readonly TimeSpan EndWait = TimeSpan.FromSeconds(2);

    private readonly FeedDownloader _downloader = new(handler);
    private readonly Lock _gate = new();
    private CancellationTokenSource? _running;
    private Task _look = Task.CompletedTask;
    private bool _ended;
    private volatile VelopackAsset? _downloaded;
    private volatile string? _note;

    /// <summary>
    /// The tray's line about the feed: null while the feed is taken or none is set, and the refusal's line otherwise.
    /// Changed before <see cref="Looked"/> is raised.
    /// </summary>
    public string? Note => _note;

    /// <summary>The update downloaded and checked, waiting to be applied; null when there is none.</summary>
    public VelopackAsset? Downloaded => _downloaded;

    /// <summary>Raised on the look's thread once a look ends, with how it ended.</summary>
    public event Action<UpdateLook>? Looked;

    /// <summary>
    /// Starts a look at the feed <paramref name="feedSetting"/> names, off the caller's thread, unless one runs or the app is
    /// stopping. The task ends with the look, which never throws.
    /// </summary>
    public Task<UpdateLook> Look(string? feedSetting)
    {
        lock (_gate)
        {
            if (_ended || _running is not null)
            {
                return Task.FromResult(UpdateLook.Busy);
            }

            var stop = new CancellationTokenSource();
            _running = stop;
            var look = Run(feedSetting, stop);
            _look = look;
            return look;
        }
    }

    /// <summary>Runs one look off the caller's thread, and frees its <paramref name="stop"/> once it ends.</summary>
    private Task<UpdateLook> Run(string? feedSetting, CancellationTokenSource stop) =>
        Task.Run(async () =>
        {
            UpdateLook look;
            try
            {
                look = await LookAsync(feedSetting, stop.Token);
            }
            finally
            {
                lock (_gate)
                {
                    _running = null;
                }

                stop.Dispose();
            }

            Looked?.Invoke(look);
            return look;
        });

    /// <summary>Stops the look running, as when the game starts; a later <see cref="Look"/> starts one again.</summary>
    public void Cancel()
    {
        lock (_gate)
        {
            _running?.Cancel();
        }
    }

    /// <summary>Stops the look running and starts no other, as the app stops.</summary>
    public void End()
    {
        lock (_gate)
        {
            _ended = true;
            _running?.Cancel();
        }
    }

    /// <summary>
    /// Ends the look running and waits for it, for at most <see cref="EndWait"/>, so that the downloader is not disposed
    /// under it; a look that outlasts the wait is left to the process's end, and Velopack clears what it left.
    /// </summary>
    public void Dispose()
    {
        End();
        Task look;
        lock (_gate)
        {
            look = _look;
        }

        try
        {
            look.Wait(EndWait);
        }
        catch (AggregateException)
        {
            // A handler of Looked that threw; the look itself never does.
        }

        _downloader.Dispose();
    }

    private async Task<UpdateLook> LookAsync(string? feedSetting, CancellationToken stop)
    {
        var feed = UpdateFeed.Parse(feedSetting);
        _note = feed is RefusedFeed refused ? refused.Note : null;
        switch (feed)
        {
            case NoFeed:
                log.Debug("No update feed is set, so no update is looked for");
                return UpdateLook.NoFeed;
            case RefusedFeed:
                log.Warning("The update feed is refused, since it is neither an HTTPS address nor a folder's full path");
                return UpdateLook.FeedRefused;
        }

        if (locator.AppId is not { } packId || locator.CurrentlyInstalledVersion is not { } installed)
        {
            log.Info("The app runs from outside an install, so no update is looked for");
            return UpdateLook.NotInstalled;
        }

        try
        {
            var source = new FeedSource(feed, _downloader, packId, installed, stop);
            var manager = new CheckedUpdateManager(source, locator, stop);
            log.Info(feed is WebFeed ? "Looking for an update at the feed's address" : "Looking for an update in the feed's folder");
            var update = await manager.CheckForUpdatesAsync();
            if (source.Refused > 0)
            {
                log.Warning($"The feed lists {source.Refused} entries the app refuses: with no SHA-256, of another pack ID, or with a file name that leaves the feed");
            }

            if (update is null)
            {
                log.Info("No update above the installed version");
                return UpdateLook.UpToDate;
            }

            var target = update.TargetFullRelease;
            if (update.IsDowngrade || target.Version <= installed || !UpdateChecks.IsAcceptable(target, packId))
            {
                throw new UpdateRefusedException("The update is not above the installed version, or not the install's own");
            }

            stop.ThrowIfCancellationRequested();
            await manager.DownloadUpdatesAsync(update, progress: null, stop);

            // Velopack takes a package already in the packages' folder without checking it, so it is checked here.
            var path = UpdateChecks.PackagePath(locator, target);
            try
            {
                await UpdateChecks.VerifyAsync(target, path, stop);
            }
            catch (UpdateRefusedException)
            {
                FeedDownloader.Delete(path);
                throw;
            }

            _downloaded = target;
            log.Info($"Update {target.Version.ToNormalizedString()} downloaded and checked");
            return UpdateLook.Downloaded;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            log.Info("The look for an update was stopped");
            return UpdateLook.Stopped;
        }
        catch (UpdateRefusedException e)
        {
            log.Warning($"An update was refused: {e.Message}");
            return UpdateLook.Refused;
        }
        catch (Exception e)
        {
            log.Warning($"The look for an update failed: {AppLog.Describe(e)}");
            return UpdateLook.Failed;
        }
    }
}
