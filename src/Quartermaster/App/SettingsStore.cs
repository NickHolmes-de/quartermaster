using System.Text.Json;
using Quartermaster.Logging;

namespace Quartermaster.App;

/// <summary>
/// Reads <c>settings.json</c> once at the start and writes it when a setting changes (docs/app.md "The
/// Settings").
/// </summary>
internal sealed class SettingsStore(string path, AppLog log)
{
    /// <summary>The settings' file name in the app's folder.</summary>
    public const string FileName = "settings.json";

    /// <summary>
    /// The settings in the file. A file that is missing gives the defaults; one that can't be read gives the
    /// defaults too, is logged by the exception's type, and is left as it is until a setting changes.
    /// </summary>
    public Settings Load()
    {
        if (!File.Exists(path))
        {
            return new Settings();
        }

        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize(stream, SettingsJsonContext.Default.Settings) ?? new Settings();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            log.Warning($"The settings can't be read, so the defaults are used: {e.GetType().Name}");
            return new Settings();
        }
    }

    /// <summary>
    /// Writes the settings through a temporary file that then replaces the old one, so that a crash leaves the
    /// old settings or the new, never half of either. False, logged by the exception's type, when it can't.
    /// </summary>
    public bool Save(Settings settings)
    {
        var temporary = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, SettingsJsonContext.Default.Settings));
            File.Move(temporary, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Warning($"The settings can't be written: {e.GetType().Name}");
            return false;
        }
    }
}
