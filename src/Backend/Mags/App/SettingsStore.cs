using System.Text.Json;
using Mags.Logging;

namespace Mags.App;

/// <summary>
/// Reads <c>settings.json</c> once at the start and writes it when a setting changes (docs/app-files.md "The
/// Settings"). <paramref name="wait"/> is how <see cref="Update"/> waits before it reads the file once more,
/// <see cref="Thread.Sleep(TimeSpan)"/> unless a test gives its own, so that a test can release the file during the wait
/// rather than race it with a timer.
/// </summary>
internal sealed class SettingsStore(string path, AppLog log, Action<TimeSpan>? wait = null)
{
    private readonly Action<TimeSpan> _wait = wait ?? Thread.Sleep;

    /// <summary>The settings' file name in the app's folder.</summary>
    public const string FileName = "settings.json";

    /// <summary>How long <see cref="Update"/> waits before it reads a file that could not be opened once more.</summary>
    private static readonly TimeSpan RetryWait = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// The settings in the file, or the defaults when it is missing, can't be read, or is not settings. Each failure
    /// is logged by the exception's type, and the file is left as it is.
    /// </summary>
    public Settings Load() => Read() ?? new Settings();

    /// <summary>
    /// The settings in the file: the defaults when it is missing or is not settings, which a change then replaces; null,
    /// logged by the exception's type, when it can't be read for now, as while another program holds it, so that the
    /// caller keeps what it has rather than take the defaults for the player's settings.
    /// </summary>
    public Settings? Read()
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
        catch (JsonException e)
        {
            log.Warning($"The settings are not settings, so the defaults are used: {e.GetType().Name}");
            return new Settings();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Warning($"The settings can't be read: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>
    /// Reads the file again, changes only the setting <paramref name="change"/> is for, and writes it, so that a change
    /// the background app or a console command made meanwhile is kept (docs/voice-listening.md "Picking a Button"). A
    /// file that can't be read is read once more after a moment, and when it still can't, nothing is written, so that a
    /// passing lock never costs the player's other settings. The settings as written; null when they can't be read or
    /// written.
    /// </summary>
    public Settings? Update(Func<Settings, Settings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var current = Read();
        if (current is null)
        {
            _wait(RetryWait);
            current = Read();
        }

        if (current is null)
        {
            return null;
        }

        var changed = change(current);
        return Save(changed) ? changed : null;
    }

    /// <summary>
    /// Watches the file, so that a change a console command made while the app runs takes effect: <paramref name="changed"/>
    /// is called, on the watcher's thread, at each change, so that it posts its work to the dispatcher. Null, logged by
    /// the exception's type, when the folder can't be watched.
    /// </summary>
    public FileSystemWatcher? Watch(Action changed)
    {
        try
        {
            var folder = Directory.CreateDirectory(Path.GetDirectoryName(path)!).FullName;
            var watcher = new FileSystemWatcher(folder, Path.GetFileName(path)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
            watcher.Changed += (_, _) => changed();
            watcher.Created += (_, _) => changed();
            watcher.Renamed += (_, _) => changed();
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            log.Warning($"The settings can't be watched: {e.GetType().Name}");
            return null;
        }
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
