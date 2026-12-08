using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using MagsUI.Native;

namespace MagsUI;

/// <summary>
/// The overlay's placeholder (docs/app.md "The Overlay"): a window of the UI's own process, transparent, kept on top,
/// that lets every click through, never takes the focus and is in neither Alt+Tab nor the taskbar (GAME-14). It shows
/// one reading the background app sends, in the primary screen's top-left corner. It touches nothing of the game's.
/// </summary>
internal sealed partial class OverlayWindow : Window
{
    /// <summary>The gap between the overlay and the corner of the screen's working area, in device-independent pixels.</summary>
    public const int CornerGap = 24;

    /// <summary>The extended styles GAME-14 asks for, added to the window's own.</summary>
    public const long OverlayStyles =
        NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;

    public OverlayWindow()
    {
        InitializeComponent();

        // The styles are set before the window is first shown, so that it never takes the focus or a click, and again
        // once it is open, in case Avalonia changed them as it showed the window.
        ApplyOverlayStyles();
        Opened += (_, _) => ApplyOverlayStyles();
    }

    /// <summary>
    /// Shows the overlay in the corner of the game's monitor, the <paramref name="workArea"/> in physical pixels, or of
    /// the primary screen while the game's monitor is not known, without taking the focus.
    /// </summary>
    public void ShowInCorner((int X, int Y, int Width, int Height)? workArea)
    {
        PlaceInCorner(workArea);
        if (!IsVisible)
        {
            Show();
        }
    }

    /// <summary>The window's extended styles with the overlay's added and the taskbar's taken away.</summary>
    public static long WithOverlayStyles(long styles) => (styles | OverlayStyles) & ~NativeMethods.WS_EX_APPWINDOW;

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

    private void PlaceInCorner((int X, int Y, int Width, int Height)? workArea)
    {
        if (workArea is var (x, y, _, _))
        {
            var corner = new PixelPoint(x, y);
            var scaling = Screens.ScreenFromPoint(corner)?.Scaling ?? 1;
            var gapOnGame = (int)Math.Round(CornerGap * scaling);
            Position = new PixelPoint(x + gapOnGame, y + gapOnGame);
            return;
        }

        if (Screens.Primary is not { } screen)
        {
            return;
        }

        var gap = (int)Math.Round(CornerGap * screen.Scaling);
        Position = new PixelPoint(screen.WorkingArea.X + gap, screen.WorkingArea.Y + gap);
    }
}
