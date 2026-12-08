using Mags.Protocol;

namespace Mags.Tests.Protocol;

public sealed class PanelsTests
{
    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(1.0, 1.0)]
    [InlineData(0.375, 0.25)]
    public void IsValid_SharesFromZeroToOne_IsTrue(double x, double y)
    {
        Assert.True(new PanelEntry(PanelName.Voice, Shown: true, PanelCorner.BottomLeft, x, y).IsValid());
    }

    [Theory]
    [InlineData(-0.01, 0.5)]
    [InlineData(0.5, 1.01)]
    [InlineData(double.NaN, 0.5)]
    [InlineData(0.5, double.PositiveInfinity)]
    public void IsValid_AShareOffTheMonitor_IsFalse(double x, double y)
    {
        Assert.False(new PanelEntry(PanelName.Voice, Shown: true, PanelCorner.TopLeft, x, y).IsValid());
    }

    [Fact]
    public void IsValid_APanelOrCornerTheProtocolDoesntName_IsFalse()
    {
        Assert.False(new PanelEntry((PanelName)99, Shown: true, PanelCorner.TopLeft, 0, 0).IsValid());
        Assert.False(new PanelEntry(PanelName.Status, Shown: true, (PanelCorner)99, 0, 0).IsValid());
    }
}
