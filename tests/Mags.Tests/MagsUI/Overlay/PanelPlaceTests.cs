using Mags.Protocol;
using MagsUI.Overlay;

namespace Mags.Tests.MagsUI.Overlay;

public sealed class PanelPlaceTests
{
    // A 1920 by 1080 monitor's working area, with a taskbar of 40 pixels at the bottom.
    private static readonly PixelArea FullHdWorkArea = new(0, 0, 1920, 1040);

    [Fact]
    public void Position_TopLeft_IsItsSharesInFromTheCorner()
    {
        var place = new PanelPlace(PanelCorner.TopLeft, X: 0.1, Y: 0.25);

        Assert.Equal((192, 260), place.Position(FullHdWorkArea, width: 200, height: 40));
    }

    [Fact]
    public void Position_BottomRight_HoldsItsFarEdgesFromTheCorner()
    {
        var place = new PanelPlace(PanelCorner.BottomRight, X: 0.1, Y: 0.25);

        Assert.Equal((1920 - 192 - 200, 1040 - 260 - 40), place.Position(FullHdWorkArea, width: 200, height: 40));
    }

    [Fact]
    public void Position_AgainstTheRightEdge_StaysAgainstItOnAWiderMonitor()
    {
        var place = new PanelPlace(PanelCorner.TopRight, X: 0, Y: 0);

        Assert.Equal((1920 - 300, 0), place.Position(FullHdWorkArea, width: 300, height: 40));
        Assert.Equal((2560 - 300, 0), place.Position(new PixelArea(0, 0, 2560, 1400), width: 300, height: 40));
    }

    [Fact]
    public void Position_ASecondMonitor_IsOnIt()
    {
        var place = new PanelPlace(PanelCorner.TopLeft, X: 0.5, Y: 0.5);

        Assert.Equal((1920 + 1280, -200 + 700), place.Position(new PixelArea(1920, -200, 2560, 1400), width: 100, height: 40));
    }

    [Fact]
    public void Position_PastTheEdge_IsMovedInUntilWhollyOnTheMonitor()
    {
        var place = new PanelPlace(PanelCorner.TopLeft, X: 0.95, Y: 0.99);

        Assert.Equal((1920 - 400, 1040 - 100), place.Position(FullHdWorkArea, width: 400, height: 100));
    }

    [Fact]
    public void Of_ADropNearTheTopLeft_IsHeldFromThatCorner()
    {
        var place = PanelPlace.Of(FullHdWorkArea, new PixelArea(192, 260, 200, 40));

        Assert.Equal(new PanelPlace(PanelCorner.TopLeft, 0.1, 0.25), place);
    }

    [Fact]
    public void Of_ADropNearTheBottomRight_HoldsItsFarEdges_AndComesBackToTheSamePosition()
    {
        var dropped = new PixelArea(1920 - 192 - 200, 1040 - 260 - 40, 200, 40);

        var place = PanelPlace.Of(FullHdWorkArea, dropped);

        Assert.Equal(new PanelPlace(PanelCorner.BottomRight, 0.1, 0.25), place);
        Assert.Equal((dropped.X, dropped.Y), place.Position(FullHdWorkArea, dropped.Width, dropped.Height));
    }

    [Fact]
    public void Of_ADropOnASecondMonitor_IsHeldFromItsCorner()
    {
        var work = new PixelArea(1920, -200, 2560, 1400);

        var place = PanelPlace.Of(work, new PixelArea(1920 + 2560 - 100 - 256, -200 + 140, 100, 40));

        Assert.Equal(new PanelPlace(PanelCorner.TopRight, 0.1, 0.1), place);
    }

    [Fact]
    public void Of_ADropPartlyOffTheMonitor_HasSharesFromZeroToOne()
    {
        var place = PanelPlace.Of(FullHdWorkArea, new PixelArea(-50, -30, 200, 40));

        Assert.Equal(new PanelPlace(PanelCorner.TopLeft, 0, 0), place);
    }

    [Fact]
    public void Position_LargerThanTheMonitor_IsAtItsTopLeft()
    {
        var place = new PanelPlace(PanelCorner.BottomRight, X: 0.1, Y: 0.1);

        Assert.Equal((0, 0), place.Position(new PixelArea(0, 0, 800, 600), width: 1000, height: 700));
    }
}
