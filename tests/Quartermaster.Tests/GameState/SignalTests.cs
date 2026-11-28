using Quartermaster.GameState;

namespace Quartermaster.Tests.GameState;

public class SignalTests
{
    private readonly Signal _gear = new(
        "gear", ["down", "up"], startState: "down", onState: "down",
        new Dictionary<string, string> { ["deploying"] = "down", ["retracting"] = "up" });

    [Fact]
    public void States_HoldTheRestingStatesThenTheMovingOnes()
    {
        Assert.Equal(["down", "up", "deploying", "retracting"], _gear.States);
        Assert.Equal(["down", "up"], _gear.RestingStates);
    }

    [Theory]
    [InlineData("down", "up")]
    [InlineData("up", "down")]
    [InlineData("deploying", "up")]
    [InlineData("retracting", "down")]
    public void Opposite_FlipsTheStateAMovingStateMovesTo(string state, string opposite) =>
        Assert.Equal(opposite, _gear.Opposite(state));

    [Theory]
    [InlineData("down", true)]
    [InlineData("deploying", true)]
    [InlineData("up", false)]
    [InlineData("retracting", false)]
    public void IsOn_IsTheOnStateOrMovesToIt(string state, bool on) => Assert.Equal(on, _gear.IsOn(state));

    [Fact]
    public void Opposite_OfASignalWithoutTwoRestingStates_Throws()
    {
        var mode = new Signal("mode", ["a", "b", "c"], startState: "a");

        Assert.False(mode.IsToggle);
        Assert.Throws<InvalidOperationException>(() => mode.Opposite("a"));
    }

    [Fact]
    public void New_AMovingStateThatMovesToNoRestingState_Throws() =>
        Assert.Throws<ArgumentException>(() =>
            new Signal("gear", ["down", "up"], startState: "down", moving: new Dictionary<string, string> { ["deploying"] = "sideways" }));

    [Fact]
    public void New_AMovingStartState_Throws() =>
        Assert.Throws<ArgumentException>(() =>
            new Signal("gear", ["down", "up"], startState: "deploying", moving: new Dictionary<string, string> { ["deploying"] = "down" }));
}
