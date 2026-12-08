using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using MagsUI.Native;

namespace MagsUI.Overlay;

/// <summary>
/// One panel's window (docs/overlay.md "The Panels"): a window of the UI's own process, transparent, kept on top, that
/// lets every click through, never takes the focus and is in neither Alt+Tab nor the taskbar (GAME-14). It holds the
/// panel's view on the overlay's dark, translucent background, placed at the panel's place on the game's monitor and
/// moved in until it lies wholly on it. It touches nothing of the game's, and draws only when what it shows changes.
/// </summary>
internal sealed partial class PanelWindow : Window
{
    /// <summary>The extended styles GAME-14 asks for, added to the window's own.</summary>
    public const long OverlayStyles =
        NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;

    // The working area the panel is placed on, in physical pixels; null for the primary screen's.
    private PixelArea? _work;

    /// <summary>A window for Avalonia's loader alone; the overlay makes each with its panel.</summary>
    public PanelWindow()
        : this(new OverlayPanel.Status(), new StatusPanelModel(), new VoicePanelModel())
    {
    }

    /// <param name="panel">The panel the window holds.</param>
    /// <param name="status">The status panel's model.</param>
    /// <param name="voice">The voice panel's model, whose fade the window's frame follows.</param>
    public PanelWindow(OverlayPanel panel, StatusPanelModel status, VoicePanelModel voice)
    {
        Panel = panel;
        InitializeComponent();
        Frame.Child = panel switch
        {
            OverlayPanel.Status => new StatusPanel { DataContext = status },
            OverlayPanel.Voice => new VoicePanel { DataContext = voice },
        };
        if (panel is OverlayPanel.Voice)
        {
            FadeWith(voice);
        }

        // The styles are set before the window is first shown, so that it never takes the focus or a click, and again
        // once it is open, in case Avalonia changed them as it showed the window.
        ApplyOverlayStyles();
        Opened += (_, _) =>
        {
            ApplyOverlayStyles();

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
    /// Fades the whole frame, background and text, as the voice panel fades, over the model's fade time, so that the
    /// transition runs only while it fades (docs/overlay.md "The Voice Panel").
    /// </summary>
    private void FadeWith(VoicePanelModel voice)
    {
        Transitions fade = [new DoubleTransition { Property = OpacityProperty, Duration = VoicePanelModel.FadeTime }];
        voice.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName != nameof(VoicePanelModel.Fading))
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

    private void ApplyOverlayStyles()
    {
        if (TryGetPlatformHandle()?.Handle is not { } window || window == 0)
        {
            return;
        }

        // A read that failed gives 0, which would wipe the styles Avalonia set, the topmost one among them.
        Marshal.SetLastPInvokeError(0);
        var styles = (long)NativeMethods.GetWindowLongPtr(window, NativeMethods.GWL_EXSTYLE);
        if (styles == 0 && Marshal.GetLastPInvokeError() != 0)
        {
            return;
        }

        var wanted = WithOverlayStyles(styles);
        if (wanted != styles)
        {
            NativeMethods.SetWindowLongPtr(window, NativeMethods.GWL_EXSTYLE, (nint)wanted);
        }

        // A layered window draws nothing until its attributes are set: fully opaque, so that the window's own
        // transparency is what shows.
        NativeMethods.SetLayeredWindowAttributes(window, 0, 255, NativeMethods.LWA_ALPHA);
    }
}
