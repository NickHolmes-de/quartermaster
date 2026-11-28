namespace Quartermaster.Game.GameLog;

/// <summary>
/// What a line of <c>Game.log</c> says, among the lines worth parsing (docs/game-log.md "Lines Worth Parsing").
/// </summary>
internal enum GameLogKind
{
    /// <summary>A loading screen opens.</summary>
    LoadingScreenOpened,

    /// <summary>The main menu is ready.</summary>
    MenuReady,

    /// <summary>The player is in the universe.</summary>
    InGame,

    /// <summary>The player joins a server of the universe.</summary>
    JoinedServer,

    /// <summary>The player leaves the server, to the menu or to quit.</summary>
    LeftServer,

    ArmisticeEntered,

    ArmisticeLeft,

    MonitoredSpaceEntered,

    MonitoredSpaceLeft,

    /// <summary>The player calls a ship to a hangar or pad.</summary>
    ShipCalled,

    /// <summary>The player sets a quantum target.</summary>
    QuantumTargeted,

    /// <summary>A quantum jump ends at its destination.</summary>
    QuantumArrived,

    /// <summary>The player's body is unbound, the first half of a respawn.</summary>
    PlayerUnbound,

    /// <summary>The client spawns, the second half of a respawn.</summary>
    ClientSpawned,

    /// <summary>The log's first line, which names the game's build. <see cref="GameLogEvent.Text"/> is the build number.</summary>
    BuildNamed,

    /// <summary>The game quits.</summary>
    Quit,

    /// <summary>The player enters a jurisdiction. <see cref="GameLogEvent.Text"/> is its name.</summary>
    JurisdictionEntered,
}

/// <summary>
/// One line worth parsing, with the time the game wrote on it, in UTC. <paramref name="Text"/> is the one value
/// the ledger keeps from a line of some kinds (docs/game-log.md "Lines Worth Parsing"): the build, the place of
/// <see cref="GameLogKind.InGame"/>, a jurisdiction's name, or a quantum target's destination. It is never an ID
/// or a player's name (DATA-4), and is null for every other line.
/// </summary>
internal readonly record struct GameLogEvent(GameLogKind Kind, DateTimeOffset Time, string? Text = null);
