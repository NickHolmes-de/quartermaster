using System.ComponentModel;
using System.Windows.Input;
using Mags.Protocol;
using MagsUI.Link;

namespace MagsUI.Pages;

/// <summary>
/// Status (docs/app.md "The UI Executable"): the link, the game, the telemetry service, what the build offers, voice,
/// the ledger and how many steps that count are left, each from the app's typed messages and put into the UI's own
/// words. It informs, and is not a step. Each part says it is not known while the app has not sent it since the window
/// last connected.
/// </summary>
internal sealed class StatusPageModel : PageModel, INotifyPropertyChanged
{
    /// <summary>What a part says before the app has sent it.</summary>
    public const string NotKnown = "Not known yet";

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
    public string GameText => _activity switch
    {
        null => NotKnown,
        AppActivity.Waiting => "Not running.",
        AppActivity.Recording { Channel: { } channel, Build: { } build } => $"Running on {channel}, build {build}.",
        AppActivity.Recording { Channel: { } channel } => $"Running on {channel}. Its build is known once Game.log names it.",
        AppActivity.Recording { Build: { } build } => $"Running, build {build}.",
        AppActivity.Recording => "Running.",
        AppActivity.LedgerProblem => "Not shown while the ledger can't be written.",
    };

    /// <summary>The telemetry service's state, and that user.cfg can't be read when it can't.</summary>
    public string TelemetryText => _telemetry switch
    {
        null => NotKnown,
        { Service: TelemetryService.Off, Unreadable: true } => GameTelemetryModel.UnreadableWords,
        { Service: TelemetryService.Answering, Unreadable: true } => "Answering, but user.cfg can't be read.",
        _ => _telemetry.Service switch
        {
            TelemetryService.NotKnown => "Not known: no game folder is found. Start the game, or set its folder in General.",
            TelemetryService.Off => "Not switched on.",
            TelemetryService.On => "Switched on, and waiting for the game to load in.",
            TelemetryService.Answering => "Answering.",
            _ => NotKnown,
        },
    };

    /// <summary>What the build offers through the service.</summary>
    public string OfferText => _telemetry?.Offer switch
    {
        null => NotKnown,
        BuildOffer.NotKnown => "Not known until the service answers in this game run.",
        BuildOffer.CommandsOff => "Readings only: commands are switched off in user.cfg.",
        BuildOffer.ReadingsOnly => "Readings only: this build takes no commands.",
        BuildOffer.ReadingsAndCommands { Actions: var actions } => $"Readings and commands ({actions} actions).",
    };

    /// <summary>Voice's state, as the tray's second line gives it, in the UI's own words.</summary>
    public string VoiceText => _voice?.Condition switch
    {
        null => NotKnown,
        VoiceCondition.Loading => "Loading.",
        VoiceCondition.Ready ready => Ready(ready),
        VoiceCondition.NoButtonPicked => "No push-to-talk button is picked.",
        VoiceCondition.ButtonsUnreadable => "The push-to-talk buttons can't be read.",
        VoiceCondition.ButtonDeviceMissing => "A push-to-talk button's device is missing.",
        VoiceCondition.MicrophoneDenied => "Microphone access is off in Windows' settings.",
        VoiceCondition.MicrophoneUnavailable => "The microphone is unavailable.",
        VoiceCondition.MuteKeyRefused => "The chat's mute key can't be sent.",
        VoiceCondition.MuteKeyBound => "The chat's mute key is bound in the game.",
        VoiceCondition.SpeechLibraryMissing => "The speech-to-text's DLLs are missing.",
        VoiceCondition.SpeechModelMissing => "The speech model is not in the app's folder.",
        VoiceCondition.SpeechFileFailedCheck => "A speech-to-text file failed its check.",
        VoiceCondition.SpeechModelFailed => "The speech-to-text failed to load.",
    };

    /// <summary>Whether "Try voice again" is offered, as the tray offers it.</summary>
    public bool OffersTryAgain => _voice is { OffersTryAgain: true };

    /// <summary>The ledger: recording, or why it can't be written.</summary>
    public string LedgerText => _activity switch
    {
        null => NotKnown,
        AppActivity.LedgerProblem => "It can't be written. The app's log says why.",
        AppActivity.Recording => "Recording.",
        AppActivity.Waiting => "Waiting for the game.",
    };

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

    /// <summary>Voice ready, with its notes, each after a comma, as the tray gives them.</summary>
    private static string Ready(VoiceCondition.Ready ready)
    {
        var notes = new List<string>();
        if (ready.Silent)
        {
            notes.Add("silent");
        }

        switch (ready.AnswersOff)
        {
            case AnswersOff.NoKey:
                notes.Add("answers off: no Anthropic key");
                break;
            case AnswersOff.KeyRefused:
                notes.Add("answers off: the Anthropic key was refused");
                break;
        }

        if (ready.ClipsMissing)
        {
            notes.Add("clips missing");
        }

        if (ready.VoiceMissing)
        {
            notes.Add("no speaking voice");
        }

        if (ready.MicrophoneMissing)
        {
            notes.Add("the microphone picked is missing, so push-to-talk listens on Windows' default");
        }

        return notes.Count == 0 ? "Ready." : $"Ready, {string.Join(", ", notes)}.";
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
