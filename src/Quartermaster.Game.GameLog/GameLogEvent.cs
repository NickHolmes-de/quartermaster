namespace Quartermaster.Game.GameLog;

/// <summary>
/// One line worth parsing, with the time the game wrote on it, in UTC. The five kinds that carry a value the app
/// keeps (docs/game-log-lines.md "Lines Worth Parsing", docs/game-log-travel.md) are a case each, naming their value; every other kind is a
/// <see cref="MarkerLine"/>, which carries none. A value is never an ID or a player's name (DATA-4).
/// </summary>
public union GameLogEvent(MarkerLine, BuildNamedLine, InGameLine, JurisdictionEnteredLine, QuantumTargetedLine, RouteCalculatedLine)
{
    /// <summary>What the line says.</summary>
    public GameLogKind Kind => this switch
    {
        MarkerLine marker => marker.Kind,
        BuildNamedLine => GameLogKind.BuildNamed,
        InGameLine => GameLogKind.InGame,
        JurisdictionEnteredLine => GameLogKind.JurisdictionEntered,
        QuantumTargetedLine => GameLogKind.QuantumTargeted,
        RouteCalculatedLine => GameLogKind.RouteCalculated,
    };

    /// <summary>The time the game wrote on the line, in UTC.</summary>
    public DateTimeOffset Time => this switch
    {
        MarkerLine marker => marker.Time,
        BuildNamedLine build => build.Time,
        InGameLine inGame => inGame.Time,
        JurisdictionEnteredLine jurisdiction => jurisdiction.Time,
        QuantumTargetedLine target => target.Time,
        RouteCalculatedLine route => route.Time,
    };
}

/// <summary>A line of a kind that carries no value.</summary>
public sealed record MarkerLine
{
    public MarkerLine(GameLogKind kind, DateTimeOffset time)
    {
        if (kind is GameLogKind.BuildNamed or GameLogKind.InGame or GameLogKind.JurisdictionEntered or GameLogKind.QuantumTargeted or GameLogKind.RouteCalculated)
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

/// <summary>
/// The player's ship works out a route from where it is (docs/game-log-travel.md "The Route Line"). <paramref name="Start"/>
/// is the start's display name, null when it is no name. The route's destination and the ship's ID are never kept.
/// </summary>
public sealed record RouteCalculatedLine(DateTimeOffset Time, string? Start);
