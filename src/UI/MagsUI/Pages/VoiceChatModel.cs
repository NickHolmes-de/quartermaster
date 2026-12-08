using System.ComponentModel;
using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Chat Mute Key, a section of Key Bindings: the chat's push-to-mute key (ADR 0047, docs/voice-listening.md "Muting the
/// Chat"). It lists F13 to F24 with what makes each unusable, as the app sent them, and a usable one picked is sent to
/// the app to keep. "Send key" and "Test" ask the app to send the key once, for the chat to record it, and to hold it,
/// to see the chat mute; while either runs the section says what is happening and offers "Cancel". It says Discord's steps, and that the app
/// can't see whether the chat mutes.
/// </summary>
internal sealed class VoiceChatModel : SectionModel, INotifyPropertyChanged
{
    private AppMessage.MuteKeys? _keys;
    private string _note = "";

    // A refusal made before the key in use changed, which no longer says anything about it.
    private AppMessage.ActionRefused? _staleRefusal;

    /// <param name="actions">The action running, which disables the page's actions and carries their end.</param>
    public VoiceChatModel(ActionModel actions)
        : base(KeySection.ChatMuteKey)
    {
        Actions = actions;
        Send = new RelayCommand(() => Start(SendRequested));
        Test = new RelayCommand(() => Start(TestRequested));
        actions.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(ActionModel.CanStart):
                case nameof(ActionModel.Running):
                    Raise(nameof(CanAct));
                    Raise(nameof(Running));
                    Raise(nameof(RunningText));
                    break;
                case nameof(ActionModel.LastEnded):
                case nameof(ActionModel.LastRefused):
                    Raise(nameof(EndText));
                    break;
            }
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised with the key the player picked, one the app said is usable.</summary>
    public event Action<string>? KeyRequested;

    /// <summary>Raised when the player asks the app to send the key once.</summary>
    public event Action? SendRequested;

    /// <summary>Raised when the player asks the app to hold the key.</summary>
    public event Action? TestRequested;

    /// <summary>The action running, whose "Cancel" the page shows while the key is sent or held.</summary>
    public ActionModel Actions { get; }

    public ICommand Send { get; }

    public ICommand Test { get; }

    /// <summary>Whether the app has sent the keys since the window last connected.</summary>
    public bool Known => _keys is not null;

    /// <summary>F13 to F24, each with what makes it unusable, as the app sent them.</summary>
    public IReadOnlyList<MuteKeyChoice> Keys => _keys is { } keys ? [.. keys.Keys.Select(Choice)] : [];

    /// <summary>
    /// The key shown as picked: the app's, as it last sent it. Set by the list as the player picks one, which asks the
    /// app to keep it when it is usable, and otherwise says why not and stays as it was.
    /// </summary>
    public MuteKeyChoice? Selected
    {
        get => _keys is { } keys ? Keys.FirstOrDefault(choice => choice.Key == keys.Current) : null;
        set
        {
            if (value is null || _keys is not { } keys || value.Key == keys.Current)
            {
                return;
            }

            if (value.Usable)
            {
                Note = "";
                KeyRequested?.Invoke(value.Key);
            }
            else
            {
                Note = $"{value.Text}, so it can't be the mute key.";
                Raise(nameof(Selected));
            }
        }
    }

    /// <summary>Why the key picked was not taken, or what the key in use can't do; empty when there is nothing to say.</summary>
    public string Note
    {
        get => _note is { Length: > 0 } ? _note : CurrentNote;
        private set
        {
            _note = value;
            Raise(nameof(Note));
        }
    }

    /// <summary>Whether "Send key" and "Test" can be pressed: the key in use is usable, and no action runs.</summary>
    public bool CanAct => Selected is { Usable: true } && Actions.CanStart;

    /// <summary>Whether the key is being sent or held.</summary>
    public bool Running => Actions.Running is ActionKind.SendMuteKey or ActionKind.TestMuteKey;

    /// <summary>What is happening while the key is sent or held.</summary>
    public string RunningText => (Actions.Running, Selected) switch
    {
        (ActionKind.SendMuteKey, { } key) => $"{key.Name} is sent in 5 seconds: click \"Record Keybind\" in Discord now.",
        (ActionKind.TestMuteKey, { } key) => $"{key.Name} is held for 5 seconds: Discord's mute icon should come on, and go off after.",
        _ => "",
    };

    /// <summary>How the last send or test ended, or why it did not start; empty when there is nothing to say.</summary>
    public string EndText => (Actions.LastEnded, ReferenceEquals(Actions.LastRefused, _staleRefusal) ? null : Actions.LastRefused) switch
    {
        (_, { Kind: ActionKind.SendMuteKey or ActionKind.TestMuteKey, Reason: ActionRefusal.MuteKeyUnusable }) => "The key can't be used as it is: pick a free one.",
        (_, { Kind: ActionKind.SendMuteKey or ActionKind.TestMuteKey }) => "Something else is running. Try once it ends.",
        ({ Kind: ActionKind.SendMuteKey, Outcome: var outcome }, _) => outcome switch
        {
            ActionOutcome.Done => "The key was sent. Save the keybind in Discord, then test it.",
            ActionOutcome.Cancelled => "Cancelled: the key was not sent.",
            ActionOutcome.SendRefused => Refused,
            _ => "The key was not sent. The app's log says more.",
        },
        ({ Kind: ActionKind.TestMuteKey, Outcome: var outcome }, _) => outcome switch
        {
            ActionOutcome.Done => "The key is up again. If the icon did not come on, send the key again while Discord records.",
            ActionOutcome.Cancelled => "Cancelled: the key is up again.",
            ActionOutcome.SendRefused => Refused,
            _ => "The test failed. The app's log says more.",
        },
        _ => "",
    };

    /// <summary>Shows the keys the app sent; null while the window waits for them, as after it connected again.</summary>
    public void Show(AppMessage.MuteKeys? keys)
    {
        if (keys?.Current != _keys?.Current)
        {
            _staleRefusal = Actions.LastRefused;
        }

        _keys = keys;
        _note = "";
        Raise(nameof(Known));
        Raise(nameof(Keys));
        Raise(nameof(Selected));
        Raise(nameof(Note));
        Raise(nameof(CanAct));
        Raise(nameof(EndText));
    }

    private const string Refused = "Windows refused to send the key, as it does when the chat runs as administrator and Mags does not.";

    private string CurrentNote => Selected is { Usable: false } current
        ? $"{current.Text}, so a private press opens no microphone. Pick a free key."
        : "";

    private void Start(Action? requested)
    {
        if (CanAct)
        {
            requested?.Invoke();
        }
    }

    private static MuteKeyChoice Choice(MuteKeyOption option)
    {
        var name = option.Key.ToUpperInvariant();
        var text = option switch
        {
            { Refusal: MuteKeyRefusal.BoundInGame, BoundTo: var action } => $"{name}: bound in the game to {action}",
            { Refusal: MuteKeyRefusal.PushToTalkButton, Button: ButtonMode.Shared } => $"{name}: the shared push-to-talk button",
            { Refusal: MuteKeyRefusal.PushToTalkButton } => $"{name}: the private push-to-talk button",
            { Refusal: MuteKeyRefusal.NotSendable } => $"{name}: not a key Mags can send",
            _ => name,
        };
        return new MuteKeyChoice(option.Key, name, text, option.Refusal is null);
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>A key in Chat Mute Key's list: the game's <paramref name="Key"/>, its <paramref name="Name"/>, the line shown, and whether it can be the mute key.</summary>
internal sealed record MuteKeyChoice(string Key, string Name, string Text, bool Usable);
