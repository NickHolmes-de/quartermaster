using System.ComponentModel;
using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Setting Up, the overview (ADR 0047 "The pages and their order"): each step with its state from the app's
/// <see cref="AppMessage.SetupState"/>, and for each step not done what the app is without it, in ADR 0047's words.
/// Each step opens its page in one click.
/// </summary>
internal sealed class SettingUpModel : PageModel
{
    /// <param name="open">Opens a step's page.</param>
    public SettingUpModel(Action<SettingsPage> open)
        : base(SettingsPage.SettingUp) =>
        Steps =
        [
            new(SettingsPage.GameTelemetry, "Without it: the app records from Game.log alone, with no balance and no fuel.", open),
            new(SettingsPage.VoiceFiles, "Without them: no listening and no speaking voice. The app records and reports as without voice.", open),
            new(SettingsPage.PushToTalk, "Without one: no spoken command or question.", open),
            new(SettingsPage.VoiceChat, "The app can't see whether the chat mutes: until the key is bound in the chat, a private command is heard by the chat.", open),
            new(SettingsPage.Speaking, "Without the clips: a Windows sound stands in for each clip missing.", open),
            new(SettingsPage.AnthropicKey, "Without it: no answers to questions and no debriefs from the LLM. Fixed phrases and callouts work.", open),
            new(SettingsPage.GameData, "Without it: stops unnamed, and no answer about a place.", open),
            new(SettingsPage.Overlay, "Without it: the overlay only from the tray.", open),
        ];

    /// <summary>The steps, in the first start's order.</summary>
    public IReadOnlyList<StepModel> Steps { get; }

    /// <summary>Shows the setup's state the app sent; null when none has come since the window last connected.</summary>
    public void Show(AppMessage.SetupState? state)
    {
        foreach (var step in Steps)
        {
            step.Show(state is null ? null : Done(step.Page, state));
        }
    }

    /// <summary>
    /// How many of the steps that count are not done (ADR 0050 "The opening page"): those without which part of the
    /// app does not work. Voice Chat's mute key is never marked done, and the overlay's hotkey only adds a way the tray
    /// gives, so neither counts.
    /// </summary>
    public static int StepsLeft(AppMessage.SetupState state) =>
        new[] { state.GameTelemetry, state.VoiceFiles, state.PushToTalk, state.Speaking, state.AnthropicKey, state.GameData }.Count(done => !done);

    /// <summary>Whether <paramref name="page"/>'s step is done; null for Voice Chat, which the app can't see.</summary>
    private static bool? Done(SettingsPage page, AppMessage.SetupState state) => page switch
    {
        SettingsPage.GameTelemetry => state.GameTelemetry,
        SettingsPage.VoiceFiles => state.VoiceFiles,
        SettingsPage.PushToTalk => state.PushToTalk,
        SettingsPage.Speaking => state.Speaking,
        SettingsPage.AnthropicKey => state.AnthropicKey,
        SettingsPage.GameData => state.GameData,
        SettingsPage.Overlay => state.Overlay,
        _ => null,
    };
}

/// <summary>One step on the overview: its title, its state, and what the app is without it while it is not done.</summary>
internal sealed class StepModel : INotifyPropertyChanged
{
    private string _state = Unknown;
    private bool _showsWithout;

    /// <param name="page">The step's page.</param>
    /// <param name="without">What the app is without the step.</param>
    /// <param name="open">Opens the step's page.</param>
    public StepModel(SettingsPage page, string without, Action<SettingsPage> open)
    {
        Page = page;
        Without = without;
        Open = new RelayCommand(() => open(page));
    }

    /// <summary>The state's text before the app has sent the setup's state.</summary>
    public const string Unknown = "Not known yet";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The step's page.</summary>
    public SettingsPage Page { get; }

    /// <summary>The step's title.</summary>
    public string Title => PageModel.TitleOf(Page);

    /// <summary>What the app is without the step.</summary>
    public string Without { get; }

    /// <summary>Opens the step's page.</summary>
    public ICommand Open { get; }

    /// <summary>The step's state: done, not done, or for Voice Chat, to check in the chat.</summary>
    public string State
    {
        get => _state;
        private set
        {
            if (_state == value)
            {
                return;
            }

            _state = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(State)));
        }
    }

    /// <summary>Whether what the app is without the step is shown: while it is not done, and always for Voice Chat.</summary>
    public bool ShowsWithout
    {
        get => _showsWithout;
        private set
        {
            if (_showsWithout == value)
            {
                return;
            }

            _showsWithout = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowsWithout)));
        }
    }

    /// <summary>
    /// Shows whether the step is <paramref name="done"/>; null when the app's state is not known. Voice Chat is always
    /// to check in the chat, since the app can't see it.
    /// </summary>
    public void Show(bool? done)
    {
        (State, ShowsWithout) = (done, Page) switch
        {
            (_, SettingsPage.VoiceChat) => ("Check it in your chat", true),
            (true, _) => ("Done", false),
            (false, _) => ("Not done", true),
            (null, _) => (Unknown, false),
        };
    }
}
