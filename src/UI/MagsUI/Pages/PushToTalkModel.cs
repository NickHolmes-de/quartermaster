using System.ComponentModel;
using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Push-to-Talk, a section of Key Bindings: the two modes' buttons (docs/voice-listening.md "Picking a Button"). It
/// shows each button's name as the app sent it, "Pick" asks the app to pick one, by a press within 10 seconds while
/// this window is in front, and "Clear" forgets one. While a pick runs it says what to press and offers "Cancel"; its end says what was heard,
/// a refusal or a key the game sees too.
/// </summary>
internal sealed class PushToTalkModel : SectionModel, INotifyPropertyChanged
{
    private ButtonMode _picking;
    private AppMessage.ButtonHeard? _heard;

    /// <param name="settings">The settings' state, whose buttons' names the page shows.</param>
    /// <param name="actions">The action running, which disables "Pick" and carries the pick's end.</param>
    public PushToTalkModel(StatusModel settings, ActionModel actions)
        : base(KeySection.PushToTalk)
    {
        Settings = settings;
        Actions = actions;
        PickPrivate = new RelayCommand(() => Pick(ButtonMode.Private));
        PickShared = new RelayCommand(() => Pick(ButtonMode.Shared));
        ClearPrivate = new RelayCommand(() => ClearRequested?.Invoke(ButtonMode.Private));
        ClearShared = new RelayCommand(() => ClearRequested?.Invoke(ButtonMode.Shared));
        settings.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(StatusModel.Known):
                    Raise(nameof(CanPick));
                    break;
                case nameof(StatusModel.PrivateButton):
                    Raise(nameof(PrivateText));
                    Raise(nameof(HasPrivate));
                    break;
                case nameof(StatusModel.SharedButton):
                    Raise(nameof(SharedText));
                    Raise(nameof(HasShared));
                    break;
            }
        };
        actions.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(ActionModel.CanStart):
                case nameof(ActionModel.Running):
                    Raise(nameof(CanPick));
                    Raise(nameof(Picking));
                    Raise(nameof(PressText));
                    break;
                case nameof(ActionModel.LastEnded):
                case nameof(ActionModel.LastRefused):
                    Raise(nameof(EndText));
                    break;
            }
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised with the mode whose button the player asked to pick.</summary>
    public event Action<ButtonMode>? PickRequested;

    /// <summary>Raised with the mode whose button the player asked to forget.</summary>
    public event Action<ButtonMode>? ClearRequested;

    /// <summary>The settings' state, whose buttons' names the page shows.</summary>
    public StatusModel Settings { get; }

    /// <summary>The action running, whose "Cancel" the page shows while a pick runs.</summary>
    public ActionModel Actions { get; }

    public ICommand PickPrivate { get; }

    public ICommand PickShared { get; }

    public ICommand ClearPrivate { get; }

    public ICommand ClearShared { get; }

    /// <summary>The private button's name, or that none is picked.</summary>
    public string PrivateText => Settings.PrivateButton ?? NotPicked;

    /// <summary>The shared button's name, or that none is picked.</summary>
    public string SharedText => Settings.SharedButton ?? NotPicked;

    public bool HasPrivate => Settings.PrivateButton is not null;

    public bool HasShared => Settings.SharedButton is not null;

    /// <summary>Whether "Pick" can be pressed: the app's settings are known, and no action runs.</summary>
    public bool CanPick => Settings.Known && Actions.CanStart;

    /// <summary>Whether a pick runs.</summary>
    public bool Picking => Actions.Running == ActionKind.PickButton;

    /// <summary>What to press while a pick runs.</summary>
    public string PressText => Picking
        ? $"Press the {Text(_picking)} button now: a key, or a game controller's button, within 10 seconds."
        : "";

    /// <summary>How the last pick ended, or why it did not start; empty when there is nothing to say.</summary>
    public string EndText => (Actions.LastEnded, Actions.LastRefused) switch
    {
        (_, { Kind: ActionKind.PickButton, Reason: ActionRefusal.WindowNotInFront }) => "The pick did not start, since this window was not in front. Pick again.",
        (_, { Kind: ActionKind.PickButton }) => "Something else is running. Pick once it ends.",
        ({ Kind: ActionKind.PickButton, Outcome: var outcome }, _) => Ended(outcome),
        _ => "",
    };

    /// <summary>The press a pick took, as the app sent it before the pick's end.</summary>
    public void ShowHeard(AppMessage.ButtonHeard? heard)
    {
        _heard = heard;
        Raise(nameof(EndText));
    }

    private const string NotPicked = "Not picked";

    private void Pick(ButtonMode mode)
    {
        if (!CanPick)
        {
            return;
        }

        _picking = mode;
        ShowHeard(null);
        PickRequested?.Invoke(mode);
    }

    private string Ended(ActionOutcome outcome) => (outcome, _heard) switch
    {
        (ActionOutcome.Done, { Refusal: null } heard) => heard.BoundTo is { } action
            ? $"{heard.Name} is the {Text(heard.Mode)} button. Note: it is bound in the game to {action}, so the game sees the press too."
            : $"{heard.Name} is the {Text(heard.Mode)} button.",
        (ActionOutcome.Refused, { Refusal: ButtonRefusal.OtherModesButton } heard) =>
            $"{heard.Name} is the {Text(Other(heard.Mode))} button already, so it can't be both. Pick another.",
        (ActionOutcome.Refused, { Refusal: ButtonRefusal.MuteKey } heard) =>
            $"{heard.Name} is the voice chat's mute key, so it can't be a push-to-talk button. Pick another.",
        (ActionOutcome.NothingPressed, _) => "Nothing was pressed in time, so no button was picked.",
        (ActionOutcome.Cancelled, _) => "The pick was cancelled.",
        (ActionOutcome.Failed, _) => "The pick failed, so no button was picked. The app's log says more.",
        _ => "",
    };

    private static ButtonMode Other(ButtonMode mode) => mode == ButtonMode.Private ? ButtonMode.Shared : ButtonMode.Private;

    private static string Text(ButtonMode mode) => mode == ButtonMode.Private ? "private" : "shared";

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
