using Mags.Protocol;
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
    public void Modes_Status_ShowsInTheAlwaysOnMode()
    {
        Assert.True(new OverlayPanel.Status().Modes.HasFlag(PanelModes.AlwaysOn));
    }

    [Fact]
    public void Name_EachPanel_IsItsOwn()
    {
        Assert.Equal(Enum.GetValues<PanelName>(), OverlayPanel.All.Select(panel => panel.Name).Order());
    }

    [Fact]
    public void Switchable_EachPanelThatShowsInTheAlwaysOnMode_AndNoOther()
    {
        Assert.Equal([true, true, false, true, true, true], OverlayPanel.All.Select(panel => panel.Switchable));
    }

    [Fact]
    public void Modes_Conversation_IsTheInteractiveModeAlone()
    {
        Assert.Equal(PanelModes.Interactive, new OverlayPanel.Conversation().Modes);
    }

    [Fact]
    public void DefaultPlace_Status_IsTheTopLeft()
    {
        Assert.Equal(PanelCorner.TopLeft, new OverlayPanel.Status().DefaultPlace.Corner);
    }

    [Fact]
    public void DefaultPlace_Voice_IsBelowTheStatusPanel()
    {
        var status = new OverlayPanel.Status().DefaultPlace;
        var voice = new OverlayPanel.Voice().DefaultPlace;

        Assert.Equal((status.Corner, status.X), (voice.Corner, voice.X));
        Assert.True(voice.Y > status.Y);
    }
}
