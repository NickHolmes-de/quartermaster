using System.Security;
using Mags.App;

namespace Mags.Install;

/// <summary>
/// What runs before Velopack deletes the install folder (docs/app-install.md "The Install", INSTALL-4, INSTALL-5): asks
/// the running background app to quit as the tray's "Quit" does, waits for it to end, then deletes the Run key's value
/// when it names this install's executable. It writes nothing into the data folder and opens no log (INSTALL-3).
/// </summary>
/// <param name="askToQuit">Sets the event Quit; false when there is none to set.</param>
/// <param name="waitForTheApp">Waits, for at most the time given, for the background app's mutex to be released.</param>
/// <param name="executablePath">This install's executable, <c>current\Mags.exe</c>.</param>
internal sealed class UninstallHook(Func<bool> askToQuit, Func<TimeSpan, bool> waitForTheApp, IRunKey runKey, string executablePath)
{
    /// <summary>How long the hook waits for the app, of the 60 seconds Velopack gives it.</summary>
    public static readonly TimeSpan AppWait = TimeSpan.FromSeconds(20);

    /// <summary>The hook for this process's install, on the real events, mutex and Run key.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static UninstallHook ForThisInstall(string executablePath) =>
        new(() => AppEvents.AskToQuit(), wait => SingleInstance.Released(SingleInstance.MutexName, wait), new RegistryRunKey(), executablePath);

    /// <summary>
    /// Asks the app to quit and waits for it, then sees to the Run key. Returns whether the app had ended, or was not
    /// running, within the wait.
    /// </summary>
    public bool Run()
    {
        // An app running without its Quit event can't be asked, but the wait still lets one that is quitting finish.
        askToQuit();
        var ended = waitForTheApp(AppWait);
        RemoveRunKeyValue();
        return ended;
    }

    /// <summary>
    /// Deletes the Run key's value when it names this install's executable, so that Windows doesn't start a missing one at
    /// the next logon, and leaves one that names another copy. A key that can't be read or changed is left as it is.
    /// </summary>
    private void RemoveRunKeyValue()
    {
        try
        {
            if (runKey.Get(StartWithWindows.ValueName) is { } value
                && string.Equals(value.Trim().Trim('"'), executablePath, StringComparison.OrdinalIgnoreCase))
            {
                runKey.Remove(StartWithWindows.ValueName);
            }
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            // The hook has no log and no UI: the value stays, naming an executable that is gone.
        }
    }
}
