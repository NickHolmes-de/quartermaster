using Mags.Logging;
using Mags.Protocol;
using Mags.Voice.Speaking;

namespace Mags.App;

/// <summary>
/// The playback device picked from the Speaking page (ADR 0047, docs/voice-speaking.md "Where the App Speaks"): the
/// connected devices, as <c>voice output</c> lists them, with the one the settings name, and the device kept, or
/// Windows' default. No device's name or ID is logged. Called on the dispatcher.
/// </summary>
/// <param name="devices">Lists the connected playback devices; null when Windows can't list them.</param>
/// <param name="send">Sends a message to the connected window, if one is.</param>
internal sealed class PlaybackChoice(
    SettingsStore store,
    Func<IReadOnlyList<PlaybackDevice>?> devices,
    Action<AppMessage> send,
    AppLog log)
{
    // The list last sent, so that one that says nothing new is not sent again.
    private AppMessage.PlaybackDevices? _sent;

    /// <summary>A window connected: the list is sent to it next whatever was sent before.</summary>
    public void Connected() => _sent = null;

    /// <summary>Sends the window the connected devices and the one picked, unless they are what was last sent.</summary>
    public void SendDevices(Settings settings)
    {
        var shown = Devices(devices(), settings);
        if (_sent is { } sent && Same(sent, shown))
        {
            return;
        }

        _sent = shown;
        send(shown);
    }

    /// <summary>
    /// Keeps <paramref name="id"/> as the playback device when it is connected, or forgets the one picked with null, so
    /// that the app speaks on Windows' default; the settings written, or null when nothing was written: it was refused,
    /// already held, or they can't be written. The window is sent the list either way.
    /// </summary>
    public Settings? Set(string? id, Settings settings)
    {
        // Sent whatever was sent before, so that the window's list goes back to the device in use after a refusal.
        _sent = null;
        var listed = devices();
        Settings? changed = null;
        if (id == settings.PlaybackDevice)
        {
            // Asked for what is held, as a pick that raced the console's: only answered.
        }
        else if (id is not null && listed?.Any(device => device.Id == id) != true)
        {
            log.Info("The playback device picked was not kept, since it is not connected");
        }
        else if ((changed = store.Update(current => current with { PlaybackDevice = id })) is null)
        {
            log.Warning("The playback device was not kept, since the settings can't be written");
        }
        else
        {
            log.Info(id is null ? "The app speaks on Windows' default playback device" : "The app speaks on the playback device picked");
        }

        var shown = Devices(listed, changed ?? settings);
        _sent = shown;
        send(shown);
        return changed;
    }

    private static AppMessage.PlaybackDevices Devices(IReadOnlyList<PlaybackDevice>? listed, Settings settings) => new(
        listed?.Select(device => new PlaybackOption(device.Id, device.Name, device.IsDefault)).ToList(),
        settings.PlaybackDevice);

    private static bool Same(AppMessage.PlaybackDevices one, AppMessage.PlaybackDevices other) =>
        one.Picked == other.Picked
        && (one.Devices, other.Devices) switch
        {
            (null, null) => true,
            ({ } first, { } second) => first.SequenceEqual(second),
            _ => false,
        };
}
