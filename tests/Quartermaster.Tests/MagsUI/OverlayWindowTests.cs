using MagsUI;

namespace Quartermaster.Tests.MagsUI;

public sealed class OverlayWindowTests
{
    [Fact]
    public void WithOverlayStyles_AddsGame14sStylesAndTakesTheTaskbarsAway()
    {
        const long appWindow = 0x00040000;
        const long topmost = 0x00000008;

        var styles = OverlayWindow.WithOverlayStyles(appWindow | topmost);

        Assert.Equal(0x00080000 | 0x00000020 | 0x08000000 | 0x00000080 | topmost, styles);
    }
}
