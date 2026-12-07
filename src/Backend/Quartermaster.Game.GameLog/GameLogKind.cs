namespace Quartermaster.Game.GameLog;

/// <summary>
/// What a line of <c>Game.log</c> says, among the lines worth parsing (docs/game-log-lines.md "Lines Worth Parsing", docs/game-log-travel.md).
/// </summary>
public enum GameLogKind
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

    /// <summary>The player's body is unbound, the first half of a respawn, or of a move.</summary>
    PlayerUnbound,

    /// <summary>The client spawns, the second half of a respawn, or of a move.</summary>
    ClientSpawned,

    /// <summary>The log's first line, which names the game's build, as <see cref="BuildNamedLine"/>.</summary>
    BuildNamed,

    /// <summary>The game quits.</summary>
    Quit,

    /// <summary>The player enters a jurisdiction, as <see cref="JurisdictionEnteredLine"/>.</summary>
    JurisdictionEntered,

    /// <summary>The game tells the player that emergency services are on their way: the player has died.</summary>
    PlayerDied,

    /// <summary>The player's ship works out a route from where it is, as <see cref="RouteCalculatedLine"/>.</summary>
    RouteCalculated,

    /// <summary>The player takes a contract, or the game announces one already held, as <see cref="ContractAcceptedLine"/>.</summary>
    ContractAccepted,

    /// <summary>A contract ends, as <see cref="ContractEndedLine"/>.</summary>
    ContractEnded,

    /// <summary>A contract's objective gets its marker, which names the contract's definition, as <see cref="ObjectiveMarkedLine"/>.</summary>
    ObjectiveMarked,

    /// <summary>A shop confirms the player's purchase, as <see cref="PurchasedLine"/>.</summary>
    Purchased,

    /// <summary>The player receives a blueprint, as <see cref="BlueprintReceivedLine"/>.</summary>
    BlueprintReceived,

    /// <summary>The game confirms the player's claim of a ship.</summary>
    Claimed,

    /// <summary>The player's own ship is destroyed, as <see cref="ShipLostLine"/>.</summary>
    ShipLost,

    /// <summary>The player destroys a ship that is not their own, as <see cref="ShipKilledLine"/>.</summary>
    ShipKilled,

    /// <summary>The player's crime stat is raised, without its level.</summary>
    CrimeStatRaised,

    /// <summary>The game tells the player they are bleeding: health (DATA-23), held in memory only.</summary>
    Bleeding,

    /// <summary>The game tells the player they are incapacitated: health (DATA-23), held in memory only.</summary>
    Incapacitated,
}
