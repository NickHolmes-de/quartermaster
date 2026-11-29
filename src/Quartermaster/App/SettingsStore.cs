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
    /// Reads the file again, changes only the setting <paramref name="change"/> is for, and writes it, so that a change
    /// the background app or a console command made meanwhile is kept (docs/voice.md "Picking a Button"). The
    /// settings as written; null when they can't be written.
    /// </summary>
    public Settings? Update(Func<Settings, Settings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var changed = change(Load());
        return Save(changed) ? changed : null;
    }

    /// <summary>
    /// Writes the settings through a temporary file that then replaces the old one, so that a crash leaves the
    /// old settings or the new, never half of either. The temporary file is flushed to disk before the move, as the
    /// ledger's file is, so that a power cut can't leave the move done and the bytes not yet written. False, logged by
    /// the exception's type, when it can't.
    /// </summary>
    public bool Save(Settings settings)
    {
        var temporary = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, settings, SettingsJsonContext.Default.Settings);
                file.Flush(flushToDisk: true);
            }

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
