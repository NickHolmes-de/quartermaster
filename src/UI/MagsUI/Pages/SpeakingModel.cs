using System.ComponentModel;
using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Speaking (ADR 0047, docs/voice-speaking.md "The Clips" and "Where the App Speaks"): "Make clips", with the share made
/// and "Cancel" while they are made, and "Test speech", with "Cancel" while it plays, each run by the app with the
/// speaking voice it holds; whether every clip is made, from the app's setup state; the playback device the app speaks
/// on, picked from the connected devices the app sent, or Windows' default; and the Callouts and Debriefs switches,
/// kept in step with the tray's through the app. The page shows what the app answers, never what was asked.
/// </summary>
internal sealed class SpeakingModel : PageModel, INotifyPropertyChanged
{
    /// <summary>What the list's first line says, the device Windows plays on unless another is picked.</summary>
    public const string WindowsDefault = "Windows' default";

    private AppMessage.PlaybackDevices? _devices;
    private bool? _clipsMade;

    /// <param name="settings">The settings' state the switches show and change.</param>
    /// <param name="actions">The action running, which disables the page's actions and carries their progress and end.</param>
    public SpeakingModel(StatusModel settings, ActionModel actions)
        : base(SettingsPage.Speaking)
    {
        Settings = settings;
        Actions = actions;
        MakeClips = new RelayCommand(() => Start(MakeClipsRequested));
        TestSpeech = new RelayCommand(() => Start(TestSpeechRequested));
        actions.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(ActionModel.CanStart):
                case nameof(ActionModel.Running):
                    Raise(nameof(CanAct));
                    Raise(nameof(MakingClips));
                    Raise(nameof(TestingSpeech));
                    break;
                case nameof(ActionModel.Share):
                    Raise(nameof(Percent));
                    break;
                case nameof(ActionModel.LastEnded):
                case nameof(ActionModel.LastRefused):
                    Raise(nameof(EndText));
                    break;
            }
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised with the ID of the device the player picked, or null for Windows' default.</summary>
    public event Action<string?>? DeviceRequested;

    /// <summary>Raised when the player asks the app to make the clips.</summary>
    public event Action? MakeClipsRequested;

    /// <summary>Raised when the player asks the app for the test speech.</summary>
    public event Action? TestSpeechRequested;

    /// <summary>The settings' state the switches show and change.</summary>
    public StatusModel Settings { get; }

    /// <summary>The action running, whose "Cancel" the page shows while the clips are made or the test speech plays.</summary>
    public ActionModel Actions { get; }

    public ICommand MakeClips { get; }

    public ICommand TestSpeech { get; }

    /// <summary>Whether "Make clips" and "Test speech" can be pressed: no action runs.</summary>
    public bool CanAct => Actions.CanStart;

    /// <summary>Whether the clips are being made.</summary>
    public bool MakingClips => Actions.Running == ActionKind.MakeClips;

    /// <summary>Whether the test speech plays.</summary>
    public bool TestingSpeech => Actions.Running == ActionKind.TestSpeech;

    /// <summary>The share of the clips made, from 0 to 100.</summary>
    public double Percent => (Actions.Share ?? 0) * 100;

    /// <summary>Whether every clip is made, as the app's setup state last said; empty while it is not known.</summary>
    public string ClipsText => _clipsMade switch
    {
        true => "Every clip is made.",
        false => "Some clips are missing or out of date, so a Windows sound stands in for them. Make them here.",
        null => "",
    };

    /// <summary>How the last clips or test speech ended, or why they did not start; empty when there is nothing to say.</summary>
    public string EndText => (Actions.LastEnded, Actions.LastRefused) switch
    {
        (_, { Kind: ActionKind.MakeClips or ActionKind.TestSpeech, Reason: ActionRefusal.VoiceNotLoaded }) =>
            "The speaking voice is not loaded. Download it on Voice Files, or wait while it loads, then try again.",
        (_, { Kind: ActionKind.MakeClips or ActionKind.TestSpeech }) => "Something else is running. Try once it ends.",
        ({ Kind: ActionKind.MakeClips, Outcome: var outcome }, _) => outcome switch
        {
            ActionOutcome.Done => "The clips are made.",
            ActionOutcome.Cancelled => "Stopped: the clips made so far are kept, and the rest are still missing.",
            _ => "The clips could not all be made. The app's log says more.",
        },
        ({ Kind: ActionKind.TestSpeech, Outcome: var outcome }, _) => outcome switch
        {
            ActionOutcome.Done => "That was the test speech: a clip, then a made-up answer in the speaking voice.",
            ActionOutcome.Cancelled => "The test speech was stopped.",
            _ => "The test speech failed. The app's log says more.",
        },
        _ => "",
    };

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

    /// <summary>Shows whether every clip is made, from the setup state the app sent; null while it is not known.</summary>
    public void ShowSetup(AppMessage.SetupState? state)
    {
        _clipsMade = state?.Speaking;
        Raise(nameof(ClipsText));
    }

    private void Start(Action? requested)
    {
        if (CanAct)
        {
            requested?.Invoke();
        }
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>A line of the Speaking page's list: the device's <paramref name="Id"/>, null for Windows' default, and the text shown.</summary>
internal sealed record DeviceChoice(string? Id, string Text);
