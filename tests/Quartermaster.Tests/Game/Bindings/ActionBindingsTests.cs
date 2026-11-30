using Quartermaster.Game.Bindings;
using Quartermaster.Logging;
using static Quartermaster.Tests.Game.Bindings.BindingSamples;

namespace Quartermaster.Tests.Game.Bindings;

public sealed class ActionBindingsTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly ActionBindings _bindings;

    public ActionBindingsTests()
    {
        using var file = File.OpenRead(ActionMaps);
        _bindings = ActionBindings.Merge(Defaults, ActionMapsFile.Read(file), new AppLog(_logText, TimeProvider.System, profile: null));
    }

    public void Dispose() => _logText.Dispose();

    [Fact]
    public void Merge_AnActionThePlayerLeftAlone_HasItsDefault()
    {
        var bound = _bindings.Find("seat_general", "v_emergency_exit");

        Assert.Equal(new BoundAction(EmergencyExit, new KeyBinding("u", ModifierKeys.LeftShift), "tap", IsRebound: false), bound);
    }

    [Fact]
    public void Merge_AnActionRebound_HasThePlayersBinding()
    {
        var bound = _bindings.Find("spaceship_movement", "v_toggle_landing_system");

        Assert.Equal(new BoundAction(LandingGear, new KeyBinding("m", ModifierKeys.None), "tap", IsRebound: true), bound);
    }

    [Fact]
    public void Merge_ABindingWithModifiers_HasThemAll()
    {
        var bound = _bindings.Find("spaceship_mining", "v_toggle_mining_laser_type");

        Assert.Equal(new KeyBinding("m", ModifierKeys.LeftShift | ModifierKeys.LeftCtrl), bound?.Binding);
    }

    [Fact]
    public void Merge_AKeyboardBindingThePlayerCleared_IsUnbound()
    {
        var bound = _bindings.Find("spaceship_general", "v_flightready");

        Assert.Equal(new BoundAction(FlightReady, Binding: null, "press", IsRebound: true), bound);
    }

    [Fact]
    public void Merge_AnActionWithNoDefaultReboundOnlyOnAStick_IsUnbound()
    {
        var bound = _bindings.Find("spaceship_power", "v_power_throttle_max");

        Assert.Equal(new BoundAction(ThrottleMax, Binding: null, "press", IsRebound: false), bound);
    }

    [Fact]
    public void Merge_AnActionReboundOnlyOnAStick_KeepsItsKeyboardDefault()
    {
        var bound = _bindings.Find("spaceship_view", "v_view_cycle_fwd");

        Assert.Equal(new KeyBinding("f4", ModifierKeys.None), bound?.Binding);
    }

    [Fact]
    public void Merge_ThePlayersActivationMode_ReplacesTheDefault()
    {
        var bound = _bindings.Find("spaceship_weapons", "v_weapon_staggered_fire_toggle");

        Assert.Equal(new BoundAction(StaggeredFire, new KeyBinding("s", ModifierKeys.LeftAlt), "hold", IsRebound: true), bound);
    }

    [Fact]
    public void Merge_EveryActionOfTheTable_IsThereInItsOrder_AndNoOther()
    {
        Assert.Equal(Defaults, _bindings.All.Select(bound => bound.Action));
        Assert.Null(_bindings.Find("spaceship_movement", "v_not_in_the_table"));
    }

    [Fact]
    public void Merge_ABindingThatCantBeRead_IsUnboundAndLogged()
    {
        var rebinds = new Dictionary<ActionId, PlayerRebind>
        {
            [new ActionId("spaceship_movement", "v_toggle_landing_system")] = new PlayerRebind("kb1_markerkey+markerother", ""),
        };

        var bindings = ActionBindings.Merge(Defaults, rebinds, new AppLog(_logText, TimeProvider.System, profile: null));

        Assert.Null(bindings.Find("spaceship_movement", "v_toggle_landing_system")?.Binding);
        var log = _logText.ToString();
        Assert.Contains("WARN The binding of spaceship_movement/v_toggle_landing_system can't be read, so it is unbound: FormatException", log, StringComparison.Ordinal);

        // DATA-6: the player's binding text is not logged.
        Assert.DoesNotContain("marker", log, StringComparison.OrdinalIgnoreCase);
    }
}
