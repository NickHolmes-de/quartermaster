using System.Globalization;

namespace Mags.Game.GameLog;

/// <summary>
/// One line worth parsing, with the time the game wrote on it, in UTC. The kinds that carry a value the app keeps
/// (docs/game-log-lines.md "Lines Worth Parsing", docs/game-log-travel.md, docs/game-log.md "The Crew Member's Lines")
/// are a case each, naming their values; every other kind is a
/// <see cref="MarkerLine"/>, which carries none. A value is never a player's ID or name (DATA-4); the only IDs are a
/// contract's and its definition's, which name what the game defines and not the player (docs/ledger-runs.md "A Contract" and "A Contract's Faction").
/// </summary>
public union GameLogEvent(
    MarkerLine,
    BuildNamedLine,
    InGameLine,
    JurisdictionEnteredLine,
    QuantumTargetedLine,
    RouteCalculatedLine,
    ContractAcceptedLine,
    ContractEndedLine,
    ObjectiveMarkedLine,
    PurchasedLine,
    BlueprintReceivedLine,
    ShipLostLine,
    ShipKilledLine)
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
        ContractAcceptedLine => GameLogKind.ContractAccepted,
        ContractEndedLine => GameLogKind.ContractEnded,
        ObjectiveMarkedLine => GameLogKind.ObjectiveMarked,
        PurchasedLine => GameLogKind.Purchased,
        BlueprintReceivedLine => GameLogKind.BlueprintReceived,
        ShipLostLine => GameLogKind.ShipLost,
        ShipKilledLine => GameLogKind.ShipKilled,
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
        ContractAcceptedLine accepted => accepted.Time,
        ContractEndedLine ended => ended.Time,
        ObjectiveMarkedLine marked => marked.Time,
        PurchasedLine purchased => purchased.Time,
        BlueprintReceivedLine blueprint => blueprint.Time,
        ShipLostLine lost => lost.Time,
        ShipKilledLine killed => killed.Time,
    };
}

/// <summary>A line of a kind that carries no value.</summary>
public sealed record MarkerLine
{
    public MarkerLine(GameLogKind kind, DateTimeOffset time)
    {
        if (kind is GameLogKind.BuildNamed or GameLogKind.InGame or GameLogKind.JurisdictionEntered or GameLogKind.QuantumTargeted or GameLogKind.RouteCalculated
            or GameLogKind.ContractAccepted or GameLogKind.ContractEnded or GameLogKind.ObjectiveMarked or GameLogKind.Purchased or GameLogKind.BlueprintReceived
            or GameLogKind.ShipLost or GameLogKind.ShipKilled)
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

/// <summary>
/// The notification <c>Contract Accepted</c> (docs/game-log-travel.md "Contracts"): the player takes a contract, or the
/// game announces one already held. <paramref name="Contract"/> is the contract's ID, null when it is no GUID or the
/// empty one. <paramref name="Title"/> is the notification's title, null when it is no name, and is only for matching
/// 5.0's tracked contract in memory (docs/ledger-runs.md "A Contract"): it is never written, logged or sent, so that the
/// record's text leaves it out.
/// </summary>
public sealed record ContractAcceptedLine(DateTimeOffset Time, Guid? Contract, string? Title)
{
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"{nameof(ContractAcceptedLine)} {{ Time = {Time:O}, Contract = {Contract}, Title = {(Title is null ? "none" : "withheld")} }}");
}

/// <summary>
/// <c>&lt;EndMission&gt;</c>: a contract ends. <paramref name="Contract"/> is its ID, null when it is no GUID or the empty
/// one, and <paramref name="End"/> how it ended, null when the line's <c>CompletionType</c> is no word. The handle and
/// the player's ID in the line are never read (DATA-4).
/// </summary>
public sealed record ContractEndedLine(DateTimeOffset Time, Guid? Contract, ContractEnd? End);

/// <summary>
/// <c>&lt;CLocalMissionPhaseMarker::CreateMarker&gt;</c>: an objective's marker. <paramref name="Contract"/> is the
/// contract's ID, <paramref name="Definition"/> the name of its definition (letters, digits and <c>_</c>, at most 80
/// characters), and <paramref name="DefinitionId"/> the definition's ID (docs/ledger-runs.md "A Contract's Faction"), each null when it is not what it
/// should be. No other value in the line is read.
/// </summary>
public sealed record ObjectiveMarkedLine(DateTimeOffset Time, Guid? Contract, string? Definition, Guid? DefinitionId);

/// <summary>
/// A purchase, made by a shop's buy request and kept only once the shop's answer confirms it (docs/game-log.md "The
/// Crew Member's Lines"); its time is the answer's. <paramref name="Shop"/> is the shop's internal name (letters, digits,
/// <c>_</c> and <c>-</c>), <paramref name="Item"/> the item's class name (letters, digits and <c>_</c>), each at most 80
/// characters; <paramref name="Quantity"/> is a whole number above 0 and <paramref name="ClientPrice"/> the decimal the
/// client sent, the unit's or the whole purchase's. Each is null when it is not what it should be. The player's, the
/// shop's and the kiosk's IDs and the item's GUID are never read (DATA-4).
/// </summary>
public sealed record PurchasedLine(DateTimeOffset Time, string? Shop, string? Item, int? Quantity, decimal? ClientPrice);

/// <summary>
/// The notification <c>Received Blueprint</c>. <paramref name="Item"/> is the item's display name, null when it is no
/// name.
/// </summary>
public sealed record BlueprintReceivedLine(DateTimeOffset Time, string? Item);

/// <summary>
/// <c>&lt;Vehicle Destroyed&gt;</c> for a ship whose owner is the player: the player's own ship lost, whatever its
/// killer. <paramref name="Class"/> is the ship's class (letters, digits and <c>_</c>, at most 80 characters) and
/// <paramref name="Reason"/> why, as the game names it (only letters), each null when it is not what it should be. No
/// ID or name from the line is in it (DATA-4).
/// </summary>
public sealed record ShipLostLine(DateTimeOffset Time, string? Class, string? Reason);

/// <summary>
/// <c>&lt;Vehicle Destroyed&gt;</c> for a ship the player destroyed and does not own. <paramref name="Class"/> and
/// <paramref name="Reason"/> are as in <see cref="ShipLostLine"/>. No ID or name from the line is in it (DATA-4).
/// </summary>
public sealed record ShipKilledLine(DateTimeOffset Time, string? Class, string? Reason);
