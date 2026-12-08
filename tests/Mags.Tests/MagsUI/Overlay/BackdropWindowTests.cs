using Mags.Protocol;
using MagsUI.Overlay;

namespace Mags.Tests.MagsUI.Overlay;

public sealed class BackdropWindowTests
{
    [Fact]
    public void WithBackdropStyles_TakesClicksButNeverTheFocus()
    {
        const long appWindow = 0x00040000;
        const long clickThrough = 0x00000020;
        const long topmost = 0x00000008;

        var styles = BackdropWindow.WithBackdropStyles(appWindow | clickThrough | topmost);

        Assert.Equal(0x00080000 | 0x08000000 | 0x00000080 | topmost, styles);
    }

    [Fact]
    public void ClosesText_AHotkey_NamesIt()
    {
        Assert.Equal("Ctrl+Shift+O closes", BackdropWindow.ClosesText(new Hotkey("o", Ctrl: true, Alt: false, Shift: true, Win: false)));
    }

    [Fact]
    public void ClosesText_NoHotkey_NamesTheOverlaysHotkey()
    {
        Assert.Equal("The overlay's hotkey closes", BackdropWindow.ClosesText(null));
    }
}
