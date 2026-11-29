using Quartermaster.Game.Input;

namespace Quartermaster.Tests.Game.Input;

public class PressTests
{
    [Theory]
    [InlineData("tap", nameof(Tap))]
    [InlineData("press", nameof(Tap))]
    [InlineData("smart_toggle", nameof(Tap))]
    [InlineData("", nameof(Tap))]
    [InlineData("double_tap", nameof(DoubleTap))]
    [InlineData("double_tap_nonblocking", nameof(DoubleTap))]
    [InlineData("hold", nameof(Hold))]
    [InlineData("all", nameof(Hold))]
    public void For_AnActivationMode_GivesThePressThatSuitsIt(string mode, string type)
    {
        Assert.Equal(type, Name(Press.For(mode)));
    }

    [Theory]
    [InlineData("delayed_press", 350)]
    [InlineData("delayed_press_quicker", 250)]
    [InlineData("delayed_press_medium", 600)]
    [InlineData("delayed_press_long", 1600)]
    [InlineData("delayed_hold_long", 1600)]
    public void For_ADelayedMode_HoldsPastItsThreshold(string mode, int milliseconds)
    {
        Assert.Equal(new HoldFor(TimeSpan.FromMilliseconds(milliseconds)), Press.For(mode).Value);
    }

    private static string Name(Press press) => press switch
    {
        Tap => nameof(Tap),
        DoubleTap => nameof(DoubleTap),
        Hold => nameof(Hold),
        HoldFor => nameof(HoldFor),
    };
}
