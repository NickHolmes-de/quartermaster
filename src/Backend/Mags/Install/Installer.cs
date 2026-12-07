using Velopack;
using Velopack.Locators;
using Velopack.Logging;

namespace Mags.Install;

/// <summary>
/// Velopack's part in the background executable's start (ADR 0045, docs/app-install.md "The Install"), its first line:
/// a start with one of Velopack's hook arguments runs the hook and exits here, so that the app never starts for it.
/// </summary>
internal static class Installer
{
    /// <summary>
    /// Runs Velopack's start: a hook's argument runs that hook and ends the process; any other start returns. No update
    /// is applied here (<c>SetAutoApplyOnStartup(false)</c>), so that only the app decides when one is. A start Velopack
    /// fails in goes on without it, unlogged, since the app's log is not open yet, so that a fault in the install never
    /// stops the recording.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static void Run(string[] args)
    {
        var executable = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Mags.exe");
        try
        {
            VelopackApp.Build()
                .SetArgs(args)
                .SetLogger(NullVelopackLogger.Instance)
                .SetLocator(new InstalledLocator(executable, new DefaultProcessImpl(NullVelopackLogger.Instance)))
                .SetAutoApplyOnStartup(false)
                .OnBeforeUninstallFastCallback(_ => UninstallHook.ForThisInstall(executable).Run())
                .Run();
        }
        catch (Exception)
        {
            // A hook's own failure ends the process inside Velopack, so only a start that is not a hook comes here.
        }
    }
}
