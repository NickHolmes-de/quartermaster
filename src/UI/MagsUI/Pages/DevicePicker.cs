using System.ComponentModel;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// A list of the Audio page that picks a device: Windows' default first, then each connected device the app sent, with
/// the one the app holds shown as picked. A pick asks the app, and the list shows what the app answers, never what was
/// asked, so that a pick refused goes back.
/// </summary>
/// <param name="unlisted">What the note says when Windows' devices can't be listed.</param>
/// <param name="missing">What the note says when the device picked is not connected.</param>
internal sealed class DevicePicker(string unlisted, string missing) : INotifyPropertyChanged
{
    /// <summary>What the list's first line says, the device Windows uses unless another is picked.</summary>
    public const string WindowsDefault = "Windows' default";

    private IReadOnlyList<DeviceOption>? _devices;
    private string? _picked;
    private bool _shown;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised with the ID of the device the player picked, or null for Windows' default.</summary>
    public event Action<string?>? Requested;

    /// <summary>Whether the app has sent the devices it could list since the window last connected.</summary>
    public bool Known => _shown && _devices is not null;

    /// <summary>Windows' default first, then each connected device, as the app sent them.</summary>
    public IReadOnlyList<DeviceChoice> Devices => Known
        ? [new DeviceChoice(null, WindowsDefault), .. _devices!.Select(device => new DeviceChoice(device.Id, device.IsDefault ? $"{device.Name} (Windows' default)" : device.Name))]
        : [];

    /// <summary>
    /// The device shown as picked: the app's, as it last sent it, or none while the one picked is not connected. Set by
    /// the list as the player picks one, which asks the app to keep it.
    /// </summary>
    public DeviceChoice? Selected
    {
        get => Devices.FirstOrDefault(choice => choice.Id == _picked);
        set
        {
            if (value is null || !Known || value.Id == _picked)
            {
                return;
            }

            Requested?.Invoke(value.Id);
        }
    }

    /// <summary>Why the list can't be used as it is; empty when there is nothing to say.</summary>
    public string Note => !_shown ? ""
        : _devices is not { } devices ? unlisted
        : _picked is { } picked && devices.All(device => device.Id != picked) ? missing
        : "";

    /// <summary>Shows the <paramref name="devices"/> the app sent, null when Windows can't list them, and the one <paramref name="picked"/>.</summary>
    public void Show(IReadOnlyList<DeviceOption>? devices, string? picked)
    {
        _devices = devices;
        _picked = picked;
        _shown = true;
        RaiseAll();
    }

    /// <summary>Shows nothing while the window waits for the app's list, as after it connected again.</summary>
    public void Clear()
    {
        _devices = null;
        _picked = null;
        _shown = false;
        RaiseAll();
    }

    /// <summary>A pick that did not reach the app: the list goes back to the device the app holds.</summary>
    public void PutBack() => Raise(nameof(Selected));

    private void RaiseAll()
    {
        Raise(nameof(Known));
        Raise(nameof(Devices));
        Raise(nameof(Selected));
        Raise(nameof(Note));
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>A line of a device list: the device's <paramref name="Id"/>, null for Windows' default, and the text shown.</summary>
internal sealed record DeviceChoice(string? Id, string Text);
