using System.Security;
using Microsoft.Win32;
using Quartermaster.Logging;

namespace Quartermaster.App;

/// <summary>
/// The value of the per-user Run key, which starts the app with Windows.
/// </summary>
internal interface IRunKey
{
    /// <summary>The value's text, or null when there is none.</summary>
    string? Get(string name);

    void Set(string name, string value);

    void Remove(string name);
}

/// <summary>
/// The real Run key, <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class RegistryRunKey : IRunKey
{
    private const string Path = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public string? Get(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Path);
        return key?.GetValue(name) as string;
    }

    public void Set(string name, string value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Path);
        key.SetValue(name, value, RegistryValueKind.String);
    }

    public void Remove(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Path, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}

/// <summary>
/// Keeps the Run key's value in line with the setting (docs/app.md "The Process"). Windows' own Startup apps
/// page keeps its choice apart from the value, so the app never overrides it.
/// </summary>
internal sealed class StartWithWindows(IRunKey key, string executablePath, AppLog log)
{
    /// <summary>The Run key's value name.</summary>
    public const string ValueName = "Quartermaster";

    /// <summary>
    /// Makes the value what the setting says: with <paramref name="wanted"/>, the executable's full path in
    /// quotes, written when it is missing or names another path, as after the executable moved; without it,
    /// no value. False, logged by the exception's type, when the key can't be read or written.
    /// </summary>
    public bool Apply(bool wanted)
    {
        try
        {
            var current = key.Get(ValueName);
            if (wanted)
            {
                var expected = $"\"{executablePath}\"";
                if (!string.Equals(current, expected, StringComparison.OrdinalIgnoreCase))
                {
                    key.Set(ValueName, expected);
                    log.Info(current is null ? "The app will start with Windows" : "The path the app starts with in Windows was updated");
                }
            }
            else if (current is not null)
            {
                key.Remove(ValueName);
                log.Info("The app will not start with Windows");
            }

            return true;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            log.Warning($"The Run key can't be changed: {e.GetType().Name}");
            return false;
        }
    }
}
