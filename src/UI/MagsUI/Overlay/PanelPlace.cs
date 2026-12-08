using Mags.Protocol;

namespace MagsUI.Overlay;

/// <summary>A rectangle in physical pixels: a monitor's working area, or a panel's window.</summary>
internal readonly record struct PixelArea(int X, int Y, int Width, int Height);

/// <summary>
/// A panel's place, held relative to the game's monitor so that it survives a change of resolution or of monitor
/// (docs/overlay.md "Placing a Panel"): the <paramref name="Corner"/> nearest the panel, and its distance from that
/// corner as a share of the working area's width (<paramref name="X"/>) and height (<paramref name="Y"/>).
/// </summary>
internal sealed record PanelPlace(PanelCorner Corner, double X, double Y)
{
    /// <summary>
    /// Where a panel of <paramref name="width"/> by <paramref name="height"/> physical pixels goes on a monitor whose
    /// working area is <paramref name="work"/>: its top-left corner, moved in until the panel lies wholly on the
    /// monitor, or at its top-left corner when the panel is larger, so that a smaller monitor can't hide one.
    /// </summary>
    public (int Left, int Top) Position(PixelArea work, int width, int height)
    {
        var fromLeft = (int)Math.Round(X * work.Width);
        var fromTop = (int)Math.Round(Y * work.Height);
        var left = Corner is PanelCorner.TopLeft or PanelCorner.BottomLeft
            ? work.X + fromLeft
            : work.X + work.Width - fromLeft - width;
        var top = Corner is PanelCorner.TopLeft or PanelCorner.TopRight
            ? work.Y + fromTop
            : work.Y + work.Height - fromTop - height;
        return (Within(left, work.X, work.Width, width), Within(top, work.Y, work.Height, height));
    }

    /// <summary>
    /// The place of a panel whose window is <paramref name="window"/> on a monitor whose working area is
    /// <paramref name="work"/>, both in physical pixels, as a drag ends: the corner nearest the window's centre, and its
    /// distance from that corner as shares of the working area, each from 0 to 1, so that it lies on the monitor.
    /// </summary>
    public static PanelPlace Of(PixelArea work, PixelArea window)
    {
        var right = window.X + (window.Width / 2.0) > work.X + (work.Width / 2.0);
        var bottom = window.Y + (window.Height / 2.0) > work.Y + (work.Height / 2.0);
        var fromSide = right ? work.X + work.Width - (window.X + window.Width) : window.X - work.X;
        var fromEdge = bottom ? work.Y + work.Height - (window.Y + window.Height) : window.Y - work.Y;
        var corner = (right, bottom) switch
        {
            (false, false) => PanelCorner.TopLeft,
            (true, false) => PanelCorner.TopRight,
            (false, true) => PanelCorner.BottomLeft,
            (true, true) => PanelCorner.BottomRight,
        };
        return new PanelPlace(corner, Share(fromSide, work.Width), Share(fromEdge, work.Height));
    }

    /// <summary>The place an entry holds.</summary>
    public static PanelPlace Of(PanelEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new PanelPlace(entry.Corner, entry.X, entry.Y);
    }

    private static double Share(int distance, int room) => room <= 0 ? 0 : Math.Clamp((double)distance / room, 0, 1);

    private static int Within(int at, int start, int room, int size) => Math.Max(start, Math.Min(at, start + room - size));
}
