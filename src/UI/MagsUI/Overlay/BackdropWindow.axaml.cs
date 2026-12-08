using Avalonia;
using Avalonia.Controls;
using Mags.Protocol;
using MagsUI.Native;

namespace MagsUI.Overlay;

/// <summary>
/// The interactive mode's backdrop (docs/overlay.md "The Modes"): a window of the UI's own process over the whole of the
/// game's monitor, dimmed a little, under the panels. It takes every click not on a panel, so that none reaches the game
/// (GAME-24), but never the focus, so that a click on it leaves the panel that has the focus with it and doesn't raise
/// it over the panels. At its top it names the hotkey that closes the mode.
/// </summary>
internal sealed partial class BackdropWindow : Window
{
    /// <summary>The backdrop's extended styles: a layered tool window that never takes the focus, but takes clicks.</summary>
    public const long BackdropStyles = NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;

    public BackdropWindow()
    {
        InitializeComponent();
        ApplyStyles();
        Opened += (_, _) => ApplyStyles();
    }

    /// <summary>The line at its top: the hotkey that closes the mode, by its name.</summary>
    public static string ClosesText(Hotkey? hotkey) =>
        hotkey is { } held ? $"{held.Text} closes" : "The overlay's hotkey closes";

    /// <summary>The window's extended styles with the backdrop's added and the taskbar's and click-through taken away.</summary>
    public static long WithBackdropStyles(long styles) =>
        (styles | BackdropStyles) & ~(NativeMethods.WS_EX_APPWINDOW | NativeMethods.WS_EX_TRANSPARENT);

    /// <summary>
    /// Shows the backdrop over <paramref name="monitor"/>, in physical pixels, or the primary screen while it is not
    /// known, naming <paramref name="hotkey"/>, without taking the focus; whether it shows, which it doesn't while no
    /// screen is known.
    /// </summary>
    public bool ShowOver(PixelArea? monitor, Hotkey? hotkey)
    {
        Closes.Text = ClosesText(hotkey);
        PixelArea area;
        if (monitor is { } known)
        {
            area = known;
        }
        else if (Screens.Primary is { } screen)
        {
            area = new PixelArea(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height);
        }
        else
        {
            return false;
        }

        var scaling = Screens.ScreenFromPoint(new PixelPoint(area.X, area.Y))?.Scaling ?? 1;
        var position = new PixelPoint(area.X, area.Y);
        if (Position != position)
        {
            Position = position;
        }

        Width = area.Width / scaling;
        Height = area.Height / scaling;
        if (!IsVisible)
        {
            Show();
        }

        return true;
    }

    private void ApplyStyles()
    {
        if (TryGetPlatformHandle()?.Handle is { } window)
        {
            NativeMethods.SetExtendedStyles(window, WithBackdropStyles);
        }
    }
}
