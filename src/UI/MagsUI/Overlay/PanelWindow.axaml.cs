using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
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

    /// <summary>How dimmed a panel switched off for the always-on mode shows in the interactive mode.</summary>
    public const double DimmedOpacity = 0.4;

    /// <summary>
    /// How far, in physical pixels, a panel must move before a press is a drag, so that a click on a panel moves nothing
    /// and writes nothing, and the panel keeps following its default place.
    /// </summary>
    public const int DragThreshold = 4;

    // The working area the panel is placed on, in physical pixels; null for the primary screen's.
    private PixelArea? _work;
    private bool _interactive;
    private readonly VoicePanelModel? _voice;

    // A drag under way: where the pointer and the window were as it began, in physical pixels.
    private (PixelPoint Pointer, PixelPoint Window)? _drag;

    /// <summary>A window for Avalonia's loader alone; the overlay makes each with its panel.</summary>
    public PanelWindow()
        : this(new OverlayPanel.Status(), new PanelModels(new StatusPanelModel(), new VoicePanelModel(), new ConversationPanelModel(), new HydrogenPanelModel(), new TripFuelPanelModel(), new EarningsPanelModel()))
    {
    }

    /// <param name="panel">The panel the window holds.</param>
    /// <param name="models">The panels' models, of which the window's view takes its panel's; the voice panel's fade the window's frame follows.</param>
    public PanelWindow(OverlayPanel panel, PanelModels models)
    {
        ArgumentNullException.ThrowIfNull(models);
        Panel = panel;
        Place = panel.DefaultPlace;
        WantedPlace = panel.DefaultPlace;
        InitializeComponent();
        PanelTitle.Text = panel.Title;
        ShownSwitch.IsVisible = panel.Switchable;
        ShownSwitch.IsChecked = true;
        ShownSwitch.Click += (_, _) => ShownChosen?.Invoke(this, ShownSwitch.IsChecked == true);
        Frame.PointerPressed += BeginDrag;
        Frame.PointerMoved += Drag;
        Frame.PointerReleased += EndDrag;
        Frame.PointerCaptureLost += (_, _) => DropNothing();
        Body.Content = panel switch
        {
            OverlayPanel.Status => new StatusPanel { DataContext = models.Status },
            OverlayPanel.Voice => new VoicePanel { DataContext = models.Voice },
            OverlayPanel.Conversation => new ConversationPanel { DataContext = models.Conversation },
            OverlayPanel.Hydrogen => new HydrogenPanel { DataContext = models.Hydrogen },
            OverlayPanel.TripFuel => new TripFuelPanel { DataContext = models.TripFuel },
            OverlayPanel.Earnings => new EarningsPanel { DataContext = models.Earnings },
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
            PlaceWindow();
        };

        // A panel whose size changes, as when its text does, is placed again, so that it keeps its corner.
        SizeChanged += (_, _) => PlaceWindow();
    }

    /// <summary>Raised as a drag ends with where the panel was dropped, for the app to keep; the window stays there until then.</summary>
    public event Action<PanelWindow, PanelPlace>? Dropped;

    /// <summary>Raised as the player flips the panel's switch, with whether it is to show in the always-on mode.</summary>
    public event Action<PanelWindow, bool>? ShownChosen;

    /// <summary>The panel the window holds.</summary>
    public OverlayPanel Panel { get; }

    /// <summary>The panel's place as the app holds it, or its default.</summary>
    public PanelPlace Place { get; private set; }

    /// <summary>Whether the panel shows in the always-on mode, as the app holds it.</summary>
    public bool Shown { get; private set; } = true;

    /// <summary>
    /// The place the player last dropped the panel at, until the app answers; else its place as the app holds it, so
    /// that a flip of the switch made before the answer doesn't send the old place.
    /// </summary>
    public PanelPlace WantedPlace { get; private set; }

    /// <summary>
    /// Whether the player last chose the panel to show in the always-on mode, as its switch shows until the app answers,
    /// so that a drop made before the answer doesn't send the switch back.
    /// </summary>
    public bool WantedShown => ShownSwitch.IsChecked == true;

    /// <summary>
    /// Shows the panel's entry as the app holds it: its place, where it is put at once, the drop it answers included,
    /// and whether it shows in the always-on mode, which its switch shows and, in the interactive mode, its dimming.
    /// </summary>
    public void ShowEntry(PanelPlace place, bool shown)
    {
        ArgumentNullException.ThrowIfNull(place);
        Place = place;
        WantedPlace = place;
        Shown = shown;
        ShownSwitch.IsChecked = shown;
        Dim();
        PlaceWindow();
    }

    /// <summary>
    /// Shows the panel at its place on the game's monitor, the <paramref name="work"/> area in physical pixels, or on the
    /// primary screen while the game's monitor is not known, without taking the focus.
    /// </summary>
    public void ShowOn(PixelArea? work)
    {
        _work = work;
        PlaceWindow();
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
        DropNothing();
        IsHitTestVisible = interactive;
        Focusable = interactive;
        Header.IsVisible = interactive;
        Frame.BorderThickness = new Thickness(interactive ? 1 : 0);
        Dim();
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

    /// <summary>
    /// The panel's body dimmed in the interactive mode while it is switched off for the always-on mode; only a panel that
    /// has the switch, so that an entry edited by hand can't dim one with no way back.
    /// </summary>
    private void Dim() => Body.Opacity = _interactive && Panel.Switchable && !Shown ? DimmedOpacity : 1;

    /// <summary>
    /// Ends a drag under way with no drop, as the capture is lost or the mode closes: the window goes back to its place,
    /// so that it never stays where nothing was kept.
    /// </summary>
    private void DropNothing()
    {
        if (_drag is null)
        {
            return;
        }

        _drag = null;
        PlaceWindow();
    }

    /// <summary>
    /// A left press anywhere on the panel in the interactive mode begins a drag, but on the switch, and on the conversation
    /// panel's own view, so that its history can still be scrolled and its field clicked.
    /// </summary>
    private void BeginDrag(object? sender, PointerPressedEventArgs e)
    {
        if (!_interactive
            || !e.GetCurrentPoint(Frame).Properties.IsLeftButtonPressed
            || (e.Source is Visual source && (Within(source, ShownSwitch) || (Panel is OverlayPanel.Conversation && Within(source, Body)))))
        {
            return;
        }

        _drag = (this.PointToScreen(e.GetPosition(this)), Position);
        e.Pointer.Capture(Frame);
        e.Handled = true;
    }

    private static bool Within(Visual source, Visual control) => source == control || control.IsVisualAncestorOf(source);

    /// <summary>Moves the window with the pointer while a drag is under way.</summary>
    private void Drag(object? sender, PointerEventArgs e)
    {
        if (_drag is not { } drag)
        {
            return;
        }

        var pointer = this.PointToScreen(e.GetPosition(this));
        Position = drag.Window + (pointer - drag.Pointer);
    }

    /// <summary>
    /// Ends a drag: the place is worked out from where the window was dropped and raised for the app to keep, and the
    /// window stays there until the app answers with the place it holds.
    /// </summary>
    private void EndDrag(object? sender, PointerReleasedEventArgs e)
    {
        if (_drag is not { } drag)
        {
            return;
        }

        _drag = null;
        e.Pointer.Capture(null);
        e.Handled = true;
        var moved = Position - drag.Window;
        if ((Math.Abs(moved.X) < DragThreshold && Math.Abs(moved.Y) < DragThreshold) || WorkArea() is not { } area)
        {
            PlaceWindow();
            return;
        }

        var window = new PixelArea(Position.X, Position.Y, (int)Math.Ceiling(Bounds.Width * area.Scaling), (int)Math.Ceiling(Bounds.Height * area.Scaling));
        WantedPlace = PanelPlace.Of(area.Work, window);
        Dropped?.Invoke(this, WantedPlace);
    }

    /// <summary>Puts the window at the panel's place, unless a drag is under way, which the pointer places.</summary>
    private void PlaceWindow()
    {
        if (_drag is not null || WorkArea() is not { } area)
        {
            return;
        }

        var (left, top) = Place.Position(
            area.Work,
            (int)Math.Ceiling(Bounds.Width * area.Scaling),
            (int)Math.Ceiling(Bounds.Height * area.Scaling));
        var position = new PixelPoint(left, top);
        if (Position != position)
        {
            Position = position;
        }
    }

    /// <summary>The working area the panel is placed on, the game's monitor's or the primary screen's, and its scaling.</summary>
    private (PixelArea Work, double Scaling)? WorkArea()
    {
        if (_work is { } game)
        {
            return (game, Screens.ScreenFromPoint(new PixelPoint(game.X, game.Y))?.Scaling ?? 1);
        }

        if (Screens.Primary is { } screen)
        {
            return (new PixelArea(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height), screen.Scaling);
        }

        return null;
    }

    private void ApplyStyles()
    {
        if (TryGetPlatformHandle()?.Handle is { } window)
        {
            NativeMethods.SetExtendedStyles(window, _interactive ? WithInteractiveStyles : WithOverlayStyles);
        }
    }
}
