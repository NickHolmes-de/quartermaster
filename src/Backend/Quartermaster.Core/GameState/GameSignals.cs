namespace Quartermaster.GameState;

/// <summary>
/// The signals, and the actions that change them, written by hand, since the game's archive does not say
/// which action toggles what. The action names are the game's, as
/// <c>actionmaps.xml</c> writes them.
/// </summary>
public static class GameSignals
{
    /// <summary>
    /// Whether the game runs, from its process, which claims it (docs/game.md "The Game's Status").
    /// </summary>
    public const string GameStatus = "game_status";

    public const string NotRunning = "not_running";

    /// <summary>The process runs and <c>Game.log</c> has said nothing yet of the game's phase.</summary>
    public const string Running = "running";

    /// <summary>A loading screen shows.</summary>
    public const string Loading = "loading";

    /// <summary>The main menu is ready.</summary>
    public const string Menu = "menu";

    /// <summary>The player is in the universe.</summary>
    public const string InGame = "in_game";

    /// <summary>Whether the player is inside an armistice zone, from <c>Game.log</c>.</summary>
    public const string Armistice = "armistice";

    /// <summary>Whether the player is inside monitored space, from <c>Game.log</c>.</summary>
    public const string MonitoredSpace = "monitored_space";

    public const string Inside = "inside";

    public const string Outside = "outside";

    /// <summary>Whether a quantum target is set, from <c>Game.log</c>: <c>targeted</c> until the jump arrives.</summary>
    public const string QuantumDrive = "quantum_drive";

    public const string Targeted = "targeted";

    public const string Idle = "idle";

    public const string LandingGear = "landing_gear";

    public const string Vtol = "vtol";

    public const string Power = "power";

    public const string PowerShields = "power_shields";

    public const string PowerThrusters = "power_thrusters";

    public const string PowerWeapons = "power_weapons";

    public const string Lights = "lights";

    public const string Gimbals = "gimbals";

    public const string Decoupled = "decoupled";

    public const string MasterMode = "master_mode";

    public const string Seat = "seat";

    public const string OperatorMode = "operator_mode";

    /// <summary>
    /// Whether the air where the player is can be breathed, from telemetry: <c>yes</c> or <c>no</c>. No action sets it,
    /// so it has no start state.
    /// </summary>
    public const string Breathable = "breathable";

    /// <summary>
    /// The keys of the ship's warning lights, as the stream names them; each is the signal <c>warning_&lt;key&gt;</c>.
    /// </summary>
    public static IReadOnlyList<string> WarningKeys { get; } =
        ["pwr", "wpn", "thr", "shld", "cool", "qdrv", "radr", "prox", "hit", "misl"];

    /// <summary>
    /// The operator modes, each set by the action <c>v_set_&lt;mode&gt;_mode</c>, but for <c>turret</c>, which
    /// has no such action.
    /// </summary>
    public static IReadOnlyList<string> OperatorModes { get; } =
        ["flight", "guns", "missile", "turret", "scan", "mining", "quantum", "refuel", "salvage"];

    public static string Warning(string key) => "warning_" + key;

    public static IReadOnlyList<Signal> All { get; } =
    [
        new(GameStatus, [NotRunning, Running, Loading, Menu, InGame], startState: Running, onState: Running),
        new(LandingGear, ["down", "up"], startState: "down", onState: "down", Moving("down", "up")),
        new(Vtol, ["on", "off"], startState: "off", onState: "on", Moving("on", "off")),
        OnOff(Power, "off"),
        OnOff(PowerShields, "on"),
        OnOff(PowerThrusters, "on"),
        OnOff(PowerWeapons, "on"),
        OnOff(Lights, "off"),
        new(Gimbals, ["locked", "unlocked"], startState: "unlocked", onState: "locked"),
        OnOff(Decoupled, "off"),
        new(MasterMode, ["nav", "scm"], startState: "scm", onState: "scm"),
        new(Seat, ["on_foot", "seated"], startState: null, onState: "seated"),
        new(OperatorMode, [.. OperatorModes], startState: "flight"),
        new(Armistice, [Inside, Outside], startState: null),
        new(MonitoredSpace, [Inside, Outside], startState: null),
        new(QuantumDrive, [Idle, Targeted], startState: null),
        new(Breathable, ["yes", "no"], startState: null),
        .. WarningKeys.Select(key => new Signal(Warning(key), ["off", "nominal", "minor", "major"], startState: null)),
    ];

    public static IReadOnlyList<ActionEffect> Effects { get; } =
    [
        new("v_toggle_landing_system", LandingGear),
        new("v_deploy_landing_system", LandingGear, "down"),
        new("v_retract_landing_system", LandingGear, "up"),
        new("v_vtol_toggle", Vtol),
        new("v_vtol_on", Vtol, "on"),
        new("v_vtol_off", Vtol, "off"),
        new("v_power_toggle", Power),
        new("v_power_set_on", Power, "on"),
        new("v_power_set_off", Power, "off"),
        new("v_power_toggle_shields", PowerShields),
        new("v_power_set_shields_on", PowerShields, "on"),
        new("v_power_set_shields_off", PowerShields, "off"),
        new("v_power_toggle_thrusters", PowerThrusters),
        new("v_power_set_thrusters_on", PowerThrusters, "on"),
        new("v_power_set_thrusters_off", PowerThrusters, "off"),
        new("v_power_toggle_weapons", PowerWeapons),
        new("v_power_set_weapons_on", PowerWeapons, "on"),
        new("v_power_set_weapons_off", PowerWeapons, "off"),
        new("v_lights", Lights),
        new("v_lights_on", Lights, "on"),
        new("v_lights_off", Lights, "off"),
        new("v_weapon_gimbals_state_toggle", Gimbals),
        new("v_weapon_gimbals_state_set_locked", Gimbals, "locked"),
        new("v_weapon_gimbals_state_set_unlocked", Gimbals, "unlocked"),
        new("v_ifcs_vector_decoupling_toggle", Decoupled),
        new("v_ifcs_vector_decoupling_on", Decoupled, "on"),
        new("v_ifcs_vector_decoupling_off", Decoupled, "off"),
        new("v_master_mode_cycle", MasterMode),
        new("v_master_mode_cycle_long", MasterMode),
        new("v_master_mode_set_nav", MasterMode, "nav"),
        new("v_master_mode_set_scm", MasterMode, "scm"),
        .. OperatorModes.Where(mode => mode != "turret").Select(mode => new ActionEffect($"v_set_{mode}_mode", OperatorMode, mode)),
    ];

    /// <summary>
    /// The signals of the player's ship, which a new ship or a respawn resets:
    /// those the actions change, but for the operator mode, and the quantum drive.
    /// </summary>
    public static IReadOnlyList<string> ShipSignals { get; } =
    [
        .. Effects.Select(effect => effect.Signal).Where(id => id != OperatorMode).Distinct(StringComparer.Ordinal),
        QuantumDrive,
    ];

    /// <summary>
    /// Whether a <c>game_status</c> state says the process runs: any but <c>not_running</c>.
    /// </summary>
    public static bool IsRunning(string? status) => status is not null && status != NotRunning;

    /// <summary>
    /// The actions that have a reading, by the action's name, written by hand: the countermeasure launches
    /// leave a count.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ActionReadings { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["v_weapon_countermeasure_decoy_launch"] = GameReadings.Decoys,
        ["v_weapon_countermeasure_noise_launch"] = GameReadings.Noise,
    };

    private static Signal OnOff(string id, string startState) => new(id, ["on", "off"], startState, onState: "on");

    /// <summary>
    /// The moving states of the gear and VTOL: <c>deploying</c> moves to <paramref name="deployed"/>, and
    /// <c>retracting</c> to <paramref name="retracted"/>.
    /// </summary>
    private static Dictionary<string, string> Moving(string deployed, string retracted) =>
        new() { ["deploying"] = deployed, ["retracting"] = retracted };
}
