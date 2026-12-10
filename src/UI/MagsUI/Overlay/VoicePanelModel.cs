using System.Collections.ObjectModel;
using System.ComponentModel;
using Mags.Protocol;
using Mags.Protocol.Text;

namespace MagsUI.Overlay;

/// <summary>A line the voice panel shows, its text cleaned (GAME-22), and whether it is what the player said.</summary>
internal sealed record VoicePanelLine(string Text, bool Heard);

/// <summary>
/// What the voice panel shows, which its view binds to with compiled bindings (docs/overlay.md "The Voice Panel"): the
/// stage while a button is held, the sign while an answer is on its way, and the last utterance with what followed,
/// at most <see cref="MostLines"/> lines, which a press clears. It appears as a stage or a line comes, unless it has
/// nothing to show, and fades
/// <see cref="Linger"/> after the panel goes idle, over <see cref="FadeTime"/>, never while a button is held, the sign
/// shows or the speaker speaks. The text came from the player's speech, the LLM or the game, so each line is cleaned
/// before it is shown (GAME-22). It is held in memory only (DATA-19). Used on the UI thread only; its timers post back
/// to it.
/// </summary>
/// <param name="post">Runs work on the UI thread: a timer's end comes on another.</param>
internal sealed class VoicePanelModel(TimeProvider time, Action<Action> post) : INotifyPropertyChanged
{
    /// <summary>The most lines the panel holds, so that it stays small over the game.</summary>
    public const int MostLines = 6;

    /// <summary>How long the panel stays once it is idle.</summary>
    public static readonly TimeSpan Linger = TimeSpan.FromSeconds(6);

    /// <summary>How long the fade takes, which the view's transition matches.</summary>
    public static readonly TimeSpan FadeTime = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// How often the sign steps while an answer is on its way: a few redraws a second, where an animation would redraw
    /// every frame, so that a wait of seconds costs little (docs/overlay.md "Its Memory and CPU").
    /// </summary>
    public static readonly TimeSpan SignStep = TimeSpan.FromSeconds(0.4);

    /// <summary>The sign's steps, in turn.</summary>
    public static readonly IReadOnlyList<string> SignSteps = ["•", "• •", "• • •"];

    private string? _stageText;
    private bool _waiting;
    private bool _showing;
    private bool _fading;
    private bool _idle = true;
    private ITimer? _timer;
    private ITimer? _signTimer;
    private int _sign;

    // Counted up by each change, so that a timer that ends after a newer change does nothing.
    private int _turn;

    /// <summary>A window for Avalonia's loader alone.</summary>
    public VoicePanelModel()
        : this(TimeProvider.System, work => work())
    {
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised as <see cref="Showing"/> changes, so that the panel's window is shown or hidden.</summary>
    public event Action? ShowingChanged;

    /// <summary>The lines, oldest first.</summary>
    public ObservableCollection<VoicePanelLine> Lines { get; } = [];

    /// <summary>"Listening", with what the chat hears, while a button is held; null otherwise.</summary>
    public string? StageText
    {
        get => _stageText;
        private set => Set(ref _stageText, value, nameof(StageText), nameof(HasStage));
    }

    /// <summary>Whether <see cref="StageText"/> shows.</summary>
    public bool HasStage => _stageText is not null;

    /// <summary>Whether the sign shows, while an answer is on its way: the one thing the panel moves.</summary>
    public bool Waiting
    {
        get => _waiting;
        private set
        {
            if (_waiting == value)
            {
                return;
            }

            Set(ref _waiting, value, nameof(Waiting));
            _signTimer?.Dispose();
            _signTimer = null;
            _sign = 0;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Sign)));
            if (value)
            {
                _signTimer = time.CreateTimer(_ => post(StepSign), null, SignStep, SignStep);
            }
        }
    }

    /// <summary>The sign as it stands, one of <see cref="SignSteps"/>.</summary>
    public string Sign => SignSteps[_sign];

    /// <summary>Whether the panel is fading, or faded, so that its view goes clear.</summary>
    public bool Fading
    {
        get => _fading;
        private set => Set(ref _fading, value, nameof(Fading));
    }

    /// <summary>Whether the panel's window is to be shown: from a stage or a line until its fade ends.</summary>
    public bool Showing
    {
        get => _showing;
        private set
        {
            if (_showing != value)
            {
                _showing = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Showing)));
                ShowingChanged?.Invoke();
            }
        }
    }

    /// <summary>The stage the app sent: a press clears the panel and listens; the panel lingers once it is idle.</summary>
    public void Show(VoicePanelStage stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        if (stage is VoicePanelStage.Listening listening)
        {
            Lines.Clear();
            StageText = ListeningText(listening.ChatMuted);
        }
        else
        {
            StageText = null;
        }

        Waiting = stage is VoicePanelStage.WaitingForAnswer;
        _idle = stage is VoicePanelStage.Idle;

        // A press that brought nothing, or speech whose lines came before the link, leaves nothing to show: the panel
        // hides at once rather than linger as an empty frame.
        if (!HasStage && !Waiting && Lines.Count == 0)
        {
            Hide();
            return;
        }

        Appear();
    }

    /// <summary>A line the app sent, cleaned and added below the others; the oldest goes past <see cref="MostLines"/>.</summary>
    public void Add(AppMessage.ConversationLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var text = line.Kind switch
        {
            ConversationKind.Sent => $"✓ {UnsafeCharacters.Replace(line.Text)}",
            ConversationKind.Heard or ConversationKind.Typed => $"“{UnsafeCharacters.Replace(line.Text)}”",
            _ => UnsafeCharacters.Replace(line.Text),
        };
        Lines.Add(new VoicePanelLine(text, line.Kind is ConversationKind.Heard or ConversationKind.Typed));
        while (Lines.Count > MostLines)
        {
            Lines.RemoveAt(0);
        }

        Appear();
    }

    /// <summary>The link went: the panel clears and hides at once, since nothing it shows is current any longer.</summary>
    public void Clear()
    {
        Lines.Clear();
        StageText = null;
        Waiting = false;
        _idle = true;
        Hide();
    }

    /// <summary>Hides the panel at once, with no fade, and ends the wait for one.</summary>
    private void Hide()
    {
        _turn++;
        _timer?.Dispose();
        _timer = null;
        Fading = false;
        Showing = false;
    }

    /// <summary>"Listening", with what the chat hears (docs/voice-listening.md "The Two Modes").</summary>
    public static string ListeningText(ChatMuted chat) => chat switch
    {
        ChatMuted.Muted => "Listening · chat muted",
        ChatMuted.Open => "Listening · chat open",
        _ => "Listening · chat not muted",
    };

    /// <summary>
    /// Shows the panel clear, and, while it is idle, starts the wait after which it fades, so that the timer runs only
    /// from the last change and never while it is busy.
    /// </summary>
    private void Appear()
    {
        var turn = ++_turn;
        _timer?.Dispose();
        _timer = null;
        Fading = false;
        Showing = true;
        if (_idle)
        {
            _timer = time.CreateTimer(_ => post(() => Fade(turn)), null, Linger, Timeout.InfiniteTimeSpan);
        }
    }

    private void StepSign()
    {
        if (!_waiting)
        {
            return;
        }

        _sign = (_sign + 1) % SignSteps.Count;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Sign)));
    }

    private void Fade(int turn)
    {
        if (turn != _turn)
        {
            return;
        }

        _timer?.Dispose();
        Fading = true;
        _timer = time.CreateTimer(_ => post(() => Faded(turn)), null, FadeTime, Timeout.InfiniteTimeSpan);
    }

    private void Faded(int turn)
    {
        if (turn != _turn)
        {
            return;
        }

        _timer?.Dispose();
        _timer = null;
        Showing = false;
    }

    private void Set<T>(ref T field, T value, params string[] names)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        foreach (var name in names)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
