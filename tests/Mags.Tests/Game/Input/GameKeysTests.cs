using Mags.Game.Bindings;
using Mags.Game.Input;
using Mags.Logging;
using Mags.Tests.Game.Bindings;

namespace Mags.Tests.Game.Input;

public sealed class GameKeysTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;

    public GameKeysTests() => _log = new AppLog(_logText, TimeProvider.System, profile: null);

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
    }

    [Theory]
    [InlineData("kb1_lctrl")]
    [InlineData("kb1_rctrl")]
    [InlineData("kb1_rshift")]
    [InlineData("kb1_lshift+lctrl")]
    public void BoundToModifier_AHeldModifierBoundAloneOrWithAnotherHeld_FindsTheAction(string input)
    {
        Assert.Equal("v_flightready", GameKeys.BoundToModifier(Bind(input), ctrl: true, alt: false, shift: true)?.Action.Name);
    }

    [Theory]
    [InlineData("kb1_lalt")]
    [InlineData("kb1_lalt+lctrl")]
    [InlineData("kb1_lctrl+o")]
    public void BoundToModifier_NotHeldOrNeedingOneNotHeld_FindsNone(string input)
    {
        // Alt is not held, Ctrl bound with Alt needs Alt down, and Ctrl+O needs O.
        Assert.Null(GameKeys.BoundToModifier(Bind(input), ctrl: true, alt: false, shift: true));
    }

    [Fact]
    public void BoundToModifier_NoModifierHeld_FindsNone()
    {
        Assert.Null(GameKeys.BoundToModifier(Bind("kb1_lctrl"), ctrl: false, alt: false, shift: false));
    }

    private ActionBindings Bind(string input)
    {
        var action = BindingSamples.FlightReady;
        var player = new Dictionary<ActionId, PlayerRebind> { [new ActionId(action.ActionMap, action.Name)] = new PlayerRebind(input, string.Empty) };
        return ActionBindings.Merge(BindingSamples.Defaults, player, _log);
    }
}
