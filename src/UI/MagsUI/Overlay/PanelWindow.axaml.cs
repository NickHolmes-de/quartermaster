using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using MagsUI.Native;

namespace MagsUI.Overlay;

/// <summary>
/// One panel's window (docs/overlay.md "The Panels"): a window of the UI's own process, transparent, kept on top, and in
/// neither Alt+Tab nor the taskbar. In the always-on mode it lets every click through and never takes the focus
/// (GAME-14); in the interactive mode it takes the mouse and the keyboard, framed with its title (GAME-24). It holds the
/// panel's view on the overlay's dark, translucent background, placed at the panel's place on the game's monitor and
/// moved in until it lies wholly on it. It touches nothing of the game's, and draws only when what it shows changes.
/// </summary>
internal sealed partial class PanelWindow : Window
{
    /// <summary>The extended styles GAME-14 asks for, added to the window's own.</summary>
    public const long OverlayStyles =
        NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;

    /// <summary>The styles the interactive mode takes away, so that the window takes clicks and the focus.</summary>
    public const long ClickThroughStyles = NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE;

    // The working area the panel is placed on, in physical pixels; null for the primary screen's.
    private PixelArea? _work;
    private bool _interactive;
    private readonly VoicePanelModel? _voice;

    /// <summary>A window for Avalonia's loader alone; the overlay makes each with its panel.</summary>
    public PanelWindow()
        : this(new OverlayPanel.Status(), new PanelModels(new StatusPanelModel(), new VoicePanelModel(), new ConversationPanelModel()))
    {
    }

    /// <param name="panel">The panel the window holds.</param>
    /// <param name="models">The panels' models, of which the window's view takes its panel's; the voice panel's fade the window's frame follows.</param>
    public PanelWindow(OverlayPanel panel, PanelModels models)
    {
        ArgumentNullException.ThrowIfNull(models);
        Panel = panel;
        InitializeComponent();
        PanelTitle.Text = panel.Title;
        Body.Content = panel switch
        {
            OverlayPanel.Status => new StatusPanel { DataContext = models.Status },
            OverlayPanel.Voice => new VoicePanel { DataContext = models.Voice },
            OverlayPanel.Conversation => new ConversationPanel { DataContext = models.Conversation },
        };
        if (panel is OverlayPanel.Voice)
        {
            _voice = models.Voice;
            FadeWith(models.Voice);
        }

        // The styles are set before the window is first shown, so that it never takes the focus or a click, and again
        // once it is open, in case Avalonia changed them as it showed the window.
        ApplyStyles();
        Opened += (_, _) =>
        {
            ApplyStyles();

            // Placed again once the window has its size, so that a panel held from a right or bottom corner never
            // shows first at a place worked out from no size.
            Place();
        };

        // A panel whose size changes, as when its text does, is placed again, so that it keeps its corner.
        SizeChanged += (_, _) => Place();
    }

    /// <summary>The panel the window holds.</summary>
    public OverlayPanel Panel { get; }

    /// <summary>
    /// Shows the panel at its place on the game's monitor, the <paramref name="work"/> area in physical pixels, or on the
    /// primary screen while the game's monitor is not known, without taking the focus.
    /// </summary>
    public void ShowOn(PixelArea? work)
    {
        _work = work;
        Place();
        if (!IsVisible)
        {
            Show();
        }
    }

    /// <summary>
    /// Puts the window in the interactive mode or takes it out: framed with its title, taking clicks and the focus, and
    /// shown whole, without fading; or back to a note that lets every click through and never takes the focus (GAME-24).
    /// </summary>
    public void SetInteractive(bool interactive)
    {
        if (_interactive == interactive)
        {
            return;
        }

        _interactive = interactive;
        IsHitTestVisible = interactive;
        Focusable = interactive;
        PanelTitle.IsVisible = interactive;
        Frame.BorderThickness = new Thickness(interactive ? 1 : 0);
        if (_voice is { } voice)
        {
            Frame.Transitions = null;
            Frame.Opacity = interactive || !voice.Fading ? 1 : 0;
        }

        ApplyStyles();
    }

    /// <summary>
    /// Activates the window and gives its panel's field the focus, where it has one, as the interactive mode opens
    /// (docs/overlay.md "The Modes").
    /// </summary>
    public void TakeTheFocus()
    {
        Activate();
        if (Body.Content is ConversationPanel conversation)
        {
            conversation.FocusField();
        }
    }

    /// <summary>Puts the window at the top of the topmost windows without activating it, above the mode's backdrop.</summary>
    public void Raise()
    {
        if (TryGetPlatformHandle()?.Handle is { } window and not 0)
        {
            NativeMethods.SetWindowPos(
                window,
                NativeMethods.HWND_TOPMOST,
                0,
                0,
                0,
                0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }
    }

    /// <summary>
    /// Fades the whole frame, background and text, as the voice panel fades, over the model's fade time, so that the
    /// transition runs only while it fades (docs/overlay.md "The Voice Panel"); never in the interactive mode.
    /// </summary>
    private void FadeWith(VoicePanelModel voice)
    {
        Transitions fade = [new DoubleTransition { Property = OpacityProperty, Duration = VoicePanelModel.FadeTime }];
        voice.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName != nameof(VoicePanelModel.Fading) || _interactive)
            {
                return;
            }

            // The fade runs out; the panel comes back at once, so that a stage shows as it comes.
            Frame.Transitions = voice.Fading ? fade : null;
            Frame.Opacity = voice.Fading ? 0 : 1;
        };
    }

    /// <summary>The window's extended styles with the overlay's added and the taskbar's taken away.</summary>
    public static long WithOverlayStyles(long styles) => (styles | OverlayStyles) & ~NativeMethods.WS_EX_APPWINDOW;

    /// <summary>
    /// The window's extended styles in the interactive mode: still layered, a tool window and out of the taskbar, but
    /// taking clicks and the focus.
    /// </summary>
    public static long WithInteractiveStyles(long styles) => WithOverlayStyles(styles) & ~ClickThroughStyles;

    private void Place()
    {
        PixelArea work;
        double scaling;
        if (_work is { } game)
        {
            work = game;
            scaling = Screens.ScreenFromPoint(new PixelPoint(game.X, game.Y))?.Scaling ?? 1;
        }
        else if (Screens.Primary is { } screen)
        {
            work = new PixelArea(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height);
            scaling = screen.Scaling;
        }
        else
        {
            return;
        }

        var (left, top) = Panel.DefaultPlace.Position(
            work,
            (int)Math.Ceiling(Bounds.Width * scaling),
            (int)Math.Ceiling(Bounds.Height * scaling));
        var position = new PixelPoint(left, top);
        if (Position != position)
        {
            Position = position;
        }
    }

    private void ApplyStyles()
    {
        if (TryGetPlatformHandle()?.Handle is { } window)
        {
            NativeMethods.SetExtendedStyles(window, _interactive ? WithInteractiveStyles : WithOverlayStyles);
        }
    }
}
