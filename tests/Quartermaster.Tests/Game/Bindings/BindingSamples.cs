using Quartermaster.Game.Bindings;

namespace Quartermaster.Tests.Game.Bindings;

/// <summary>
/// A small table of defaults, and the sample player's files in <c>Samples/</c>, which rebind some of them.
/// </summary>
internal static class BindingSamples
{
    public static readonly DefaultAction EmergencyExit =
        new("seat_general", "v_emergency_exit", "kb1_u+lshift", "tap", "Vehicles - Seats and Operator Modes", "Emergency Exit Seat");

    public static readonly DefaultAction FlightReady =
        new("spaceship_general", "v_flightready", "kb1_r", "press", "Vehicles - Other", "Flight Ready");

    public static readonly DefaultAction CycleView =
        new("spaceship_view", "v_view_cycle_fwd", "kb1_f4", "tap", "Flight - View", "Cycle camera view");

    public static readonly DefaultAction LandingGear =
        new("spaceship_movement", "v_toggle_landing_system", "kb1_n", "tap", "Flight - Movement", "Landing System (Toggle)");

    public static readonly DefaultAction LaserType =
        new("spaceship_mining", "v_toggle_mining_laser_type", "", "press", "Vehicles - Mining", "Switch Mining Laser");

    public static readonly DefaultAction StaggeredFire =
        new("spaceship_weapons", "v_weapon_staggered_fire_toggle", "", "press", "Vehicles - Weapons", "Staggered Fire (Toggle)");

    public static readonly DefaultAction ThrottleMax =
        new("spaceship_power", "v_power_throttle_max", "", "press", "Vehicles - Power", "Power Throttle Max");

    public static readonly IReadOnlyList<DefaultAction> Defaults =
        [EmergencyExit, FlightReady, CycleView, LandingGear, LaserType, StaggeredFire, ThrottleMax];

    /// <summary>The player's file, which rebinds the landing gear to <c>m</c>.</summary>
    public static string ActionMaps => Path.Combine(AppContext.BaseDirectory, "Game", "Bindings", "Samples", "actionmaps.xml");

    /// <summary>The player's file after the landing gear is rebound to <c>ralt+l</c>.</summary>
    public static string ActionMapsRebound => Path.Combine(AppContext.BaseDirectory, "Game", "Bindings", "Samples", "actionmaps-rebound.xml");
}
