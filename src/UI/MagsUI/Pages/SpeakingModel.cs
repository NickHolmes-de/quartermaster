using System.ComponentModel;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Speaking (ADR 0047, docs/voice-speaking.md "Where the App Speaks"): the playback device the app speaks on, picked
/// from the connected devices the app sent, or Windows' default, and the Callouts and Debriefs switches, kept in step
/// with the tray's through the app. The page shows what the app answers, never what was asked.
/// </summary>
internal sealed class SpeakingModel : PageModel, INotifyPropertyChanged
{
    /// <summary>What the list's first line says, the device Windows plays on unless another is picked.</summary>
    public const string WindowsDefault = "Windows' default";

    private AppMessage.PlaybackDevices? _devices;

    /// <param name="settings">The settings' state the switches show and change.</param>
    public SpeakingModel(StatusModel settings)
        : base(SettingsPage.Speaking) => Settings = settings;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised with the ID of the device the player picked, or null for Windows' default.</summary>
    public event Action<string?>? DeviceRequested;

    /// <summary>The settings' state the switches show and change.</summary>
    public StatusModel Settings { get; }

    /// <summary>Whether the app has sent the devices it could list since the window last connected.</summary>
    public bool DevicesKnown => _devices is { Devices: not null };

    /// <summary>Windows' default first, then each connected device, as the app sent them.</summary>
    public IReadOnlyList<DeviceChoice> Devices => _devices is { Devices: { } devices }
        ? [new DeviceChoice(null, WindowsDefault), .. devices.Select(device => new DeviceChoice(device.Id, device.IsDefault ? $"{device.Name} (Windows' default)" : device.Name))]
        : [];

    /// <summary>
    /// The device shown as picked: the app's, as it last sent it, or none while the one picked is not connected. Set by
    /// the list as the player picks one, which asks the app to keep it.
    /// </summary>
    public DeviceChoice? Selected
    {
        get => Devices.FirstOrDefault(choice => choice.Id == _devices?.Picked);
        set
        {
            if (value is null || _devices is not { Devices: not null } devices || value.Id == devices.Picked)
            {
                return;
            }

            DeviceRequested?.Invoke(value.Id);
        }
    }

    /// <summary>Why the list can't be used as it is; empty when there is nothing to say.</summary>
    public string DeviceNote => _devices switch
    {
        { Devices: null } => "Windows' playback devices can't be listed, so the device can't be changed here.",
        { Picked: { } picked, Devices: { } devices } when devices.All(device => device.Id != picked) =>
            "The device picked is not connected, so Mags speaks on Windows' default until it is back.",
        _ => "",
    };

    /// <summary>Shows the devices the app sent; null while the window waits for them, as after it connected again.</summary>
    public void ShowDevices(AppMessage.PlaybackDevices? devices)
    {
        _devices = devices;
        Raise(nameof(DevicesKnown));
        Raise(nameof(Devices));
        Raise(nameof(Selected));
        Raise(nameof(DeviceNote));
    }

    /// <summary>A pick that did not reach the app: the list goes back to the device the app holds.</summary>
    public void PutDeviceBack() => Raise(nameof(Selected));

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>A line of the Speaking page's list: the device's <paramref name="Id"/>, null for Windows' default, and the text shown.</summary>
internal sealed record DeviceChoice(string? Id, string Text);
