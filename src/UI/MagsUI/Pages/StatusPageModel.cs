using System.ComponentModel;
using System.Windows.Input;
using Mags.Protocol;
using MagsUI.Link;

namespace MagsUI.Pages;

/// <summary>
/// Status (docs/app-ui.md "The Settings Window"): the link, the game, the telemetry service, what the build offers, voice,
/// the ledger and how many steps that count are left, each from the app's typed messages and put into the UI's own
/// words (<see cref="StatusWords"/>). It informs, and is not a step. Each part says it is not known while the app has
/// not sent it since the window last connected.
/// </summary>
internal sealed class StatusPageModel : PageModel, INotifyPropertyChanged
{
    /// <summary>What a part says before the app has sent it.</summary>
    public const string NotKnown = StatusWords.NotKnown;

    private LinkState _link = new Reaching();
    private AppActivity? _activity;
    private AppMessage.TelemetryState? _telemetry;
    private AppMessage.VoiceState? _voice;
    private AppMessage.SetupState? _setup;

    /// <param name="telemetry">Game Telemetry, whose "Switch on" and restart's words Status offers too.</param>
    /// <param name="open">Opens a page, as the setup's line opens Setting Up.</param>
    public StatusPageModel(GameTelemetryModel telemetry, Action<SettingsPage> open)
        : base(SettingsPage.Status)
    {
        Telemetry = telemetry;
        OpenSetup = new RelayCommand(() => open(SettingsPage.SettingUp));
        TryVoiceAgain = new RelayCommand(() =>
        {
            if (OffersTryAgain)
            {
                TryVoiceAgainRequested?.Invoke();
            }
        });
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the player asks to try voice again.</summary>
    public event Action? TryVoiceAgainRequested;

    /// <summary>Opens Setting Up.</summary>
    public ICommand OpenSetup { get; }

    /// <summary>Game Telemetry, whose "Switch on" and restart's words Status shows beside the service's state.</summary>
    public GameTelemetryModel Telemetry { get; }

    /// <summary>Asks the app to try voice again.</summary>
    public ICommand TryVoiceAgain { get; }

    /// <summary>The link to the background app, in <see cref="LinkState"/>'s words.</summary>
    public string LinkText => _link.Text;

    /// <summary>The game: not running, or running on its channel with its build once <c>Game.log</c> named it.</summary>
    public string GameText => StatusWords.Game(_activity);

    /// <summary>The telemetry service's state, and that user.cfg can't be read when it can't.</summary>
    public string TelemetryText => StatusWords.Telemetry(_telemetry);

    /// <summary>What the build offers through the service.</summary>
    public string OfferText => StatusWords.Offer(_telemetry);

    /// <summary>Voice's state, as the tray's second line gives it, in the UI's own words.</summary>
    public string VoiceText => StatusWords.Voice(_voice);

    /// <summary>Whether "Try voice again" is offered, as the tray offers it.</summary>
    public bool OffersTryAgain => _voice is { OffersTryAgain: true };

    /// <summary>The ledger: recording, or why it can't be written.</summary>
    public string LedgerText => StatusWords.Ledger(_activity);

    /// <summary>How many steps that count are not done.</summary>
    public string SetupText => _setup is not { } setup
        ? NotKnown
        : SettingUpModel.StepsLeft(setup) switch
        {
            0 => "Every step is done.",
            1 => "1 step is not done.",
            var left => $"{left} steps are not done.",
        };

    /// <summary>Shows the link's state.</summary>
    public void ShowLink(LinkState link)
    {
        _link = link;
        Raise(nameof(LinkText));
    }

    /// <summary>Shows what the app is doing; null while the window waits for it.</summary>
    public void ShowActivity(AppActivity? activity)
    {
        _activity = activity;
        Raise(nameof(GameText));
        Raise(nameof(LedgerText));
    }

    /// <summary>Shows the telemetry's state; null while the window waits for it.</summary>
    public void ShowTelemetry(AppMessage.TelemetryState? telemetry)
    {
        _telemetry = telemetry;
        Raise(nameof(TelemetryText));
        Raise(nameof(OfferText));
    }

    /// <summary>Shows voice's state; null while the window waits for it.</summary>
    public void ShowVoice(AppMessage.VoiceState? voice)
    {
        _voice = voice;
        Raise(nameof(VoiceText));
        Raise(nameof(OffersTryAgain));
    }

    /// <summary>Shows the setup's state; null while the window waits for it.</summary>
    public void ShowSetup(AppMessage.SetupState? setup)
    {
        _setup = setup;
        Raise(nameof(SetupText));
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
