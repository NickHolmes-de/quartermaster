namespace Quartermaster.Game.GameLog;

/// <summary>
/// What a line of <c>Game.log</c> says, among the lines worth parsing (docs/game-log.md "Lines Worth Parsing").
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
}

/// <summary>
/// One line worth parsing, with the time the game wrote on it, in UTC. The four kinds that carry a value the ledger
/// keeps (docs/game-log.md "Lines Worth Parsing") are a case each, naming their value; every other kind is a
/// <see cref="MarkerLine"/>, which carries none. A value is never an ID or a player's name (DATA-4).
/// </summary>
public union GameLogEvent(MarkerLine, BuildNamedLine, InGameLine, JurisdictionEnteredLine, QuantumTargetedLine)
{
    /// <summary>What the line says.</summary>
    public GameLogKind Kind => this switch
    {
        MarkerLine marker => marker.Kind,
        BuildNamedLine => GameLogKind.BuildNamed,
        InGameLine => GameLogKind.InGame,
        JurisdictionEnteredLine => GameLogKind.JurisdictionEntered,
        QuantumTargetedLine => GameLogKind.QuantumTargeted,
    };

    /// <summary>The time the game wrote on the line, in UTC.</summary>
    public DateTimeOffset Time => this switch
    {
        MarkerLine marker => marker.Time,
        BuildNamedLine build => build.Time,
        InGameLine inGame => inGame.Time,
        JurisdictionEnteredLine jurisdiction => jurisdiction.Time,
        QuantumTargetedLine target => target.Time,
    };
}

/// <summary>A line of a kind that carries no value.</summary>
public sealed record MarkerLine
{
    public MarkerLine(GameLogKind kind, DateTimeOffset time)
    {
        if (kind is GameLogKind.BuildNamed or GameLogKind.InGame or GameLogKind.JurisdictionEntered or GameLogKind.QuantumTargeted)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "A kind that carries a value has a case of its own.");
        }

        Kind = kind;
        Time = time;
    }

    public GameLogKind Kind { get; }

    public DateTimeOffset Time { get; }
}

/// <summary>The log's first line. <paramref name="Build"/> is the build number, null when it is not only digits.</summary>
public sealed record BuildNamedLine(DateTimeOffset Time, string? Build);

/// <summary>The player is in the universe. <paramref name="Place"/> is the loading screen's place, null when it is no name.</summary>
public sealed record InGameLine(DateTimeOffset Time, string? Place);

/// <summary>The player enters a jurisdiction. <paramref name="Jurisdiction"/> is its name, null when it is no name.</summary>
public sealed record JurisdictionEnteredLine(DateTimeOffset Time, string? Jurisdiction);

/// <summary>
/// The player sets a quantum target. <paramref name="Destination"/> is its name, null when it is no name or only
/// digits, an entity ID.
/// </summary>
public sealed record QuantumTargetedLine(DateTimeOffset Time, string? Destination);
