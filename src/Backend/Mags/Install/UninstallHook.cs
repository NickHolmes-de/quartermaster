using System.Security;
using Mags.App;

namespace Mags.Install;

/// <summary>
/// What runs before Velopack deletes the install folder (docs/app-install.md "Uninstalling", INSTALL-5): deletes the Run
/// key's value when it names this install's executable. Velopack has already force-stopped the background app by then
/// (INSTALL-4, ADR 0046), so the hook doesn't ask it to quit. It writes nothing into the data folder and opens no log
/// (INSTALL-3).
/// </summary>
/// <param name="executablePath">This install's executable, <c>current\Mags.exe</c>.</param>
internal sealed class UninstallHook(IRunKey runKey, string executablePath)
{
    /// <summary>The hook for this process's install, on the real Run key.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static UninstallHook ForThisInstall(string executablePath) => new(new RegistryRunKey(), executablePath);

    /// <summary>
    /// Deletes the Run key's value when it names this install's executable, so that Windows doesn't start a missing one at
    /// the next logon, and leaves one that names another copy. A key that can't be read or changed is left as it is.
    /// </summary>
    public void Run()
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
