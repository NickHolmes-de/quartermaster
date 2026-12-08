using MagsUI.Overlay;

namespace Mags.Tests.MagsUI.Overlay;

public sealed class PanelWindowTests
{
    [Fact]
    public void WithOverlayStyles_AddsGame14sStylesAndTakesTheTaskbarsAway()
    {
        const long appWindow = 0x00040000;
        const long topmost = 0x00000008;

        var styles = PanelWindow.WithOverlayStyles(appWindow | topmost);

        Assert.Equal(0x00080000 | 0x00000020 | 0x08000000 | 0x00000080 | topmost, styles);
    }

    [Fact]
    public void WithInteractiveStyles_TakesClickThroughAndNoActivateAway_KeepsTheToolWindow()
    {
        const long appWindow = 0x00040000;
        const long topmost = 0x00000008;

        var styles = PanelWindow.WithInteractiveStyles(appWindow | topmost | PanelWindow.OverlayStyles);

        Assert.Equal(0x00080000 | 0x00000080 | topmost, styles);
    }
}
