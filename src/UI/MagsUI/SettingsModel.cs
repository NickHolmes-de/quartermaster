using System.ComponentModel;
using System.Windows.Input;
using Mags.Keys;
using Mags.Protocol;
using MagsUI.Pages;

namespace MagsUI;

/// <summary>
/// What the settings window shows, which it binds to with compiled bindings (ADR 0047): the pages in their order, the
/// page shown, the link's sentence and the settings' state (<see cref="StatusModel"/>), and the first start's walk.
/// While the app's setup state says the player has not seen the window, the walk is offered: "Next" on the overview
/// opens the first step, and "Next" and "Skip" on each step open the next, until the last returns to the overview.
/// </summary>
internal sealed class SettingsModel : INotifyPropertyChanged
{
    private readonly SettingUpModel _settingUp;
    private PageModel _current;
    private bool _walking;
    private bool _walked;
    private bool _setupSeenOwed;

    /// <param name="status">The link's sentence and the settings' state.</param>
    /// <param name="keys">Where the API keys are kept, which the Anthropic Key page writes to and deletes from.</param>
    public SettingsModel(StatusModel status, IKeyStore keys)
    {
        Status = status;
        _settingUp = new SettingUpModel(Show);
        General = new GeneralModel(status);
        VoiceFiles = new VoiceFilesModel(Actions);
        PushToTalk = new PushToTalkModel(status, Actions);
        VoiceChat = new VoiceChatModel(Actions);
        Speaking = new SpeakingModel(status, Actions);
        AnthropicKey = new AnthropicKeyModel(keys);
        GameData = new GameDataModel(Actions);
        Pages =
        [
            _settingUp,
            VoiceFiles,
            PushToTalk,
            VoiceChat,
            Speaking,
            AnthropicKey,
            GameData,
            Overlay,
            Phrases,
            General,
        ];
        _current = _settingUp;
        Next = new RelayCommand(Advance);
        Skip = new RelayCommand(Advance);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The link's sentence and the settings' state.</summary>
    public StatusModel Status { get; }

    /// <summary>The action the app runs for the window, which disables the pages' others while it runs.</summary>
    public ActionModel Actions { get; } = new();

    /// <summary>The pages, in ADR 0047's order.</summary>
    public IReadOnlyList<PageModel> Pages { get; }

    /// <summary>The overview.</summary>
    public SettingUpModel SettingUp => _settingUp;

    /// <summary>Voice Files, whose downloads the player consents to.</summary>
    public VoiceFilesModel VoiceFiles { get; }

    /// <summary>Push-to-Talk, whose buttons the player picks.</summary>
    public PushToTalkModel PushToTalk { get; }

    /// <summary>Voice Chat, whose mute key the player picks, sends and tests.</summary>
    public VoiceChatModel VoiceChat { get; }

    /// <summary>Speaking, whose playback device and switches the player sets.</summary>
    public SpeakingModel Speaking { get; }

    /// <summary>Anthropic Key, whose key the player keeps or removes in Credential Manager.</summary>
    public AnthropicKeyModel AnthropicKey { get; }

    /// <summary>Game Data, whose store of places the player updates.</summary>
    public GameDataModel GameData { get; }

    /// <summary>Overlay, whose hotkey the player picks.</summary>
    public OverlayHotkeyModel Overlay { get; } = new();

    /// <summary>Phrases, the fixed phrases whose action has no key.</summary>
    public PhrasesModel Phrases { get; } = new();

    /// <summary>General, whose folder the player picks.</summary>
    public GeneralModel General { get; }

    /// <summary>The page shown; set by the list of pages as the player picks one.</summary>
    public PageModel Current
    {
        get => _current;
        set
        {
            // The list sets null as its items are replaced, which none here are; the page stays.
            if (value is null || ReferenceEquals(_current, value))
            {
                return;
            }

            // A key typed and not kept is cleared as its page is left (DATA-25).
            if (_current is AnthropicKeyModel key)
            {
                key.Left();
            }

            _current = value;
            Raise(nameof(Current));
            if (value is VoiceFilesModel files)
            {
                files.Opened();
            }

            if (value is PhrasesModel phrases)
            {
                phrases.Opened();
            }

            Raise(nameof(ShowsWalk));
        }
    }

    /// <summary>Whether the first start's walk is under way.</summary>
    public bool Walking
    {
        get => _walking;
        private set
        {
            if (_walking == value)
            {
                return;
            }

            _walking = value;
            Raise(nameof(Walking));
            Raise(nameof(ShowsWalk));
        }
    }

    /// <summary>Whether the page shows "Next" and "Skip": during the walk, on the overview and on each step.</summary>
    public bool ShowsWalk => Walking && (_current.IsStep || _current.Page == SettingsPage.SettingUp);

    /// <summary>Opens the next step, as the step was done.</summary>
    public ICommand Next { get; }

    /// <summary>Opens the next step, leaving this one as it is.</summary>
    public ICommand Skip { get; }

    /// <summary>Shows <paramref name="page"/>, as the app's <c>showPage</c>, <c>--page</c> or a step on the overview asks.</summary>
    public void Show(SettingsPage page) => Current = Pages.First(p => p.Page == page);

    /// <summary>
    /// Shows the setup's state the app sent; null when none has come since the window last connected. A state not seen
    /// offers the walk, once per process, and owes the app a <c>setupSeen</c> once the window closes.
    /// </summary>
    public void ShowSetup(AppMessage.SetupState? state)
    {
        _settingUp.Show(state);
        Speaking.ShowSetup(state);
        AnthropicKey.ShowSetup(state);
        if (state is { Seen: false })
        {
            _setupSeenOwed = true;
            if (!_walked)
            {
                _walked = true;
                Walking = true;
            }
        }
    }

    /// <summary>
    /// The window closed: whether the app is to be sent <c>setupSeen</c>, since it opened while the setup was not
    /// seen, whether the player finished the walk or left it; true once, and the walk ends.
    /// </summary>
    public bool WindowClosed()
    {
        Walking = false;
        AnthropicKey.Left();
        var owed = _setupSeenOwed;
        _setupSeenOwed = false;
        return owed;
    }

    /// <summary>Opens the step after the one shown, or, after the last, the overview, which ends the walk.</summary>
    private void Advance()
    {
        var next = _current.Page switch
        {
            SettingsPage.SettingUp => SettingsPage.VoiceFiles,
            >= SettingsPage.VoiceFiles and < SettingsPage.Overlay => _current.Page + 1,
            _ => SettingsPage.SettingUp,
        };
        if (next == SettingsPage.SettingUp)
        {
            Walking = false;
        }

        Show(next);
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
