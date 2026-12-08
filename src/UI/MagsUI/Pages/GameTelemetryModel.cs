using System.ComponentModel;
using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Game Telemetry, the first step (ADR 0050 "Game Telemetry, the first step", docs/telemetry.md "Switching It On"): the
/// service's state as the setup check and the stream find it, "Switch on", which asks the app to add what is missing on
/// this click alone (ADR 0003, GAME-4), the restart's words while they are needed, and how the last adding ended. With
/// no game folder known it says so and opens General. Status offers the same "Switch on" and words through it.
/// </summary>
internal sealed class GameTelemetryModel : PageModel, INotifyPropertyChanged
{
    /// <summary>The restart's words, said while the game has not read what was added.</summary>
    public const string RestartWords =
        "Quit the RSI Launcher fully, from its tray icon, then start the game again: the game reads these only as it starts, and a launcher left running starts it without the new variable.";

    /// <summary>What the step and Status say while user.cfg can't be read and the service does not answer.</summary>
    public const string UnreadableWords =
        "user.cfg can't be read, so the app can't check it or switch telemetry on. Check that it can be read: the app checks again as this window opens, and as the game starts or stops.";

    private AppMessage.TelemetryState? _state;
    private AppMessage.TelemetryAdded? _added;

    /// <param name="actions">The action running, which disables "Switch on" and carries its end.</param>
    /// <param name="open">Opens a page, as the step opens General with no game folder known.</param>
    public GameTelemetryModel(ActionModel actions, Action<SettingsPage> open)
        : base(SettingsPage.GameTelemetry)
    {
        Actions = actions;
        SwitchOn = new RelayCommand(() =>
        {
            if (CanSwitchOn)
            {
                SwitchOnRequested?.Invoke();
            }
        });
        OpenGeneral = new RelayCommand(() => open(SettingsPage.General));
        actions.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(ActionModel.CanStart):
                case nameof(ActionModel.Running):
                    // What an earlier adding added is forgotten as another starts.
                    if (Adding)
                    {
                        _added = null;
                    }

                    Raise(nameof(CanSwitchOn));
                    Raise(nameof(Adding));
                    Raise(nameof(EndText));
                    break;
                case nameof(ActionModel.LastEnded):
                case nameof(ActionModel.LastRefused):
                    Raise(nameof(EndText));
                    break;
            }
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the player clicks "Switch on".</summary>
    public event Action? SwitchOnRequested;

    /// <summary>The action running.</summary>
    public ActionModel Actions { get; }

    /// <summary>Asks the app to add what is missing.</summary>
    public ICommand SwitchOn { get; }

    /// <summary>Opens General, where the game's folder is set.</summary>
    public ICommand OpenGeneral { get; }

    /// <summary>The step's state: done only while nothing is missing, even while the service answers.</summary>
    public string StateText => _state switch
    {
        null => StatusPageModel.NotKnown,
        { Service: TelemetryService.NotKnown } => "No game folder is found, so the app can't check. Start the game, or set its folder in General.",
        { Unreadable: true, Service: TelemetryService.Answering } => "The service answers, but user.cfg can't be read, so the app can't check whether the game takes commands from it.",
        { Unreadable: true } => UnreadableWords,
        { Missing: true, Service: TelemetryService.Answering } => "The service answers, but a line is missing, so the game takes no commands from the app. Switch it on to add the rest.",
        { Missing: true } => "Not switched on. Without it the app records from Game.log alone, with no balance and no fuel.",
        { Service: TelemetryService.Answering } => "Switched on, and the service answers.",
        _ => "Switched on. The service answers once the game has loaded you in.",
    };

    /// <summary>Whether no game folder is found, so that the step opens General.</summary>
    public bool NoFolder => _state is { Service: TelemetryService.NotKnown };

    /// <summary>Whether a line or the variable is missing, so that "Switch on" is shown.</summary>
    public bool Missing => _state is { Missing: true };

    /// <summary>Whether "Switch on" can be pressed: something is missing, a folder is found and no action runs.</summary>
    public bool CanSwitchOn => Missing && !NoFolder && Actions.CanStart;

    /// <summary>Whether the adding runs.</summary>
    public bool Adding => Actions.Running == ActionKind.SwitchOnTelemetry;

    /// <summary>Whether the restart's words are said.</summary>
    public bool SaysRestart => _state is { SaysRestart: true };

    /// <summary>How the last adding ended, or why it did not start; empty while one adds or there is nothing to say.</summary>
    public string EndText => Adding ? "" : (Actions.LastEnded, Actions.LastRefused) switch
    {
        (_, { Kind: ActionKind.SwitchOnTelemetry, Reason: ActionRefusal.NoGameFolder }) =>
            "No game folder is found. Start the game, or set its folder in General, then try again.",
        (_, { Kind: ActionKind.SwitchOnTelemetry }) => "Something else is running. Try once it ends.",
        ({ Kind: ActionKind.SwitchOnTelemetry, Outcome: var outcome }, _) => outcome switch
        {
            ActionOutcome.Done => Added(_added),
            ActionOutcome.NotWritten => "user.cfg or the variable could not be written, so nothing more was added. Check that the game's folder can be written to.",
            _ => "Switching it on failed. The app's log says more.",
        },
        _ => "",
    };

    /// <summary>Shows the telemetry's state the app sent; null while the window waits for it.</summary>
    public void Show(AppMessage.TelemetryState? state)
    {
        _state = state;
        Raise(nameof(StateText));
        Raise(nameof(NoFolder));
        Raise(nameof(Missing));
        Raise(nameof(CanSwitchOn));
        Raise(nameof(SaysRestart));
    }

    /// <summary>Shows what the last adding added, which the app sends before its end.</summary>
    public void ShowAdded(AppMessage.TelemetryAdded added)
    {
        _added = added;
        Raise(nameof(EndText));
    }

    /// <summary>
    /// What an adding added, in words; for none, as when the window connected again while it ran and missed what it
    /// added, only that it is done.
    /// </summary>
    public static string Added(AppMessage.TelemetryAdded? added) => added switch
    {
        null => "Done.",
        { Lines: 0, Variable: false } => "Nothing was missing.",
        { Lines: > 0, Variable: true } => $"Added {Lines(added.Lines)} to user.cfg and set the variable.",
        { Lines: > 0 } => $"Added {Lines(added.Lines)} to user.cfg.",
        _ => "Set the variable.",
    };

    private static string Lines(int count) => count == 1 ? "1 line" : $"{count} lines";

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
