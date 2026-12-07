using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace Mags.Install;

/// <summary>
/// Velopack's <see cref="UpdateManager"/> with the checks it lacks (INSTALL-9, docs/security/install-and-update.md
/// "Checking an Update Before It Is Applied"): each package and delta is checked against its entry's size and SHA-256,
/// never a SHA-1 alone, and a package rebuilt from deltas against the full release's, before Velopack moves it into
/// place or takes <c>Update.exe</c> from it. Velopack refuses a downgrade itself, since none is allowed here (INSTALL-10).
/// </summary>
/// <param name="cancellation">Stops a check of a package, which Velopack gives no token of its own.</param>
/// <param name="rebuild">
/// Rebuilds the full package from the deltas in place of Velopack's own, which runs <c>Update.exe</c>, so that a test can
/// stand in for it; null for Velopack's.
/// </param>
internal sealed class CheckedUpdateManager(
    IUpdateSource source,
    IVelopackLocator locator,
    CancellationToken cancellation,
    CheckedUpdateManager.Rebuild? rebuild = null)
    : UpdateManager(source, new UpdateOptions { AllowVersionDowngrade = false }, locator)
{
    /// <summary>Rebuilds the full package at <paramref name="targetFile"/> from the deltas of <paramref name="updates"/>.</summary>
    internal delegate Task Rebuild(UpdateInfo updates, string targetFile, Action<int> progress, CancellationToken cancellation);

    /// <summary>
    /// Checks a downloaded package or delta against its entry's size and SHA-256. Velopack calls this for each one it
    /// downloads, and a refusal of a delta makes it download the full package instead.
    /// </summary>
    protected override Task VerifyPackageChecksumAsync(VelopackAsset release, string? filePathOverride = null) =>
        UpdateChecks.VerifyAsync(release, filePathOverride ?? UpdateChecks.PackagePath(Locator, release), cancellation);

    /// <summary>
    /// Rebuilds the full package from the deltas, then checks it against the full release's entry. A refusal makes
    /// Velopack download the full package instead, and clear what the deltas left.
    /// </summary>
    protected override async Task DownloadAndApplyDeltaUpdates(UpdateInfo updates, string targetFile, Action<int> progress, CancellationToken cancelToken)
    {
        ArgumentNullException.ThrowIfNull(updates);
        if (rebuild is null)
        {
            await base.DownloadAndApplyDeltaUpdates(updates, targetFile, progress, cancelToken);
        }
        else
        {
            await rebuild(updates, targetFile, progress, cancelToken);
        }

        await UpdateChecks.VerifyAsync(updates.TargetFullRelease, targetFile, cancelToken);
    }
}
