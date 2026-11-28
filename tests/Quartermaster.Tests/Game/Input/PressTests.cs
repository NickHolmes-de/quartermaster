using Quartermaster.Game.Input;

namespace Quartermaster.Tests.Game.Input;

public class PressTests
{
    [Theory]
    [InlineData("tap", nameof(PressType.Tap))]
    [InlineData("press", nameof(PressType.Tap))]
    [InlineData("smart_toggle", nameof(PressType.Tap))]
    [InlineData("", nameof(PressType.Tap))]
    [InlineData("double_tap", nameof(PressType.DoubleTap))]
    [InlineData("double_tap_nonblocking", nameof(PressType.DoubleTap))]
    [InlineData("hold", nameof(PressType.Hold))]
    [InlineData("all", nameof(PressType.Hold))]
    public void For_AnActivationMode_GivesThePressThatSuitsIt(string mode, string type)
    {
        Assert.Equal(type, Press.For(mode).Type.ToString());
    }

    [Theory]
    [InlineData("delayed_press", 350)]
    [InlineData("delayed_press_quicker", 250)]
    [InlineData("delayed_press_medium", 600)]
    [InlineData("delayed_press_long", 1600)]
    [InlineData("delayed_hold_long", 1600)]
    public void For_ADelayedMode_HoldsPastItsThreshold(string mode, int milliseconds)
    {
        Assert.Equal(Press.HoldFor(TimeSpan.FromMilliseconds(milliseconds)), Press.For(mode));
    }
}
