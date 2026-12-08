using MagsUI.Overlay;

namespace Mags.Tests.MagsUI.Overlay;

public sealed class OverlayPanelTests
{
    [Fact]
    public void All_EachPanelOnce_ShowsInAModeAndHasAPlaceOnTheMonitor()
    {
        Assert.Equal(OverlayPanel.All.Count, OverlayPanel.All.Distinct().Count());
        Assert.All(OverlayPanel.All, panel =>
        {
            Assert.NotEqual(PanelModes.None, panel.Modes);
            Assert.InRange(panel.DefaultPlace.X, 0, 1);
            Assert.InRange(panel.DefaultPlace.Y, 0, 1);
        });
    }

    [Fact]
    public void Status_UntilTheInteractiveMode_ShowsInTheAlwaysOnMode()
    {
        Assert.True(new OverlayPanel.Status().Modes.HasFlag(PanelModes.AlwaysOn));
    }

    [Fact]
    public void DefaultPlace_Status_IsTheTopLeft()
    {
        Assert.Equal(PanelCorner.TopLeft, new OverlayPanel.Status().DefaultPlace.Corner);
    }
}
