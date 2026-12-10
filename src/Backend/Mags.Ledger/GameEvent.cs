using Mags.GameState;

namespace Mags.Ledger;

/// <summary>
/// Everything the recorder takes from the game, in the ledger's own types (docs/ledger.md "The Raw Events",
/// docs/ledger-recorder.md "What the Recorder Takes From the Game"). Adapters in <c>App</c> translate each source into a case, so that the ledger
/// depends on no source, and a source that changes changes only its adapter.
/// </summary>
public union GameEvent(
    GameStarted,
    GameStopped,
    BuildNamed,
    ServerJoined,
    InUniverse,
    ServerLeft,
    GameQuit,
    ArmisticeCrossed,
    MonitoredCrossed,
    JurisdictionEntered,
    QuantumTargeted,
    RouteCalculated,
    QuantumArrived,
    ShipCalled,
    ShipFacts,
    ContractTracked,
    StreamChanged,
    BalanceRead,
    FuelRead,
    ContractAccepted,
    ContractEnded,
    ObjectiveMarked,
    Purchased,
    BlueprintReceived,
    ShipLost,
    ShipKilled,
    Claimed);

/// <summary>The game's process started.</summary>
/// <param name="ProcessStart">When the process started; null when it can't be read.</param>
/// <param name="Channel">The install's channel, such as <c>LIVE</c>; null when the folder isn't known.</param>
/// <param name="Version">The version of the game's executable; null when it can't be read.</param>
public readonly record struct GameStarted(DateTimeOffset? ProcessStart, string? Channel, string? Version);

/// <summary>The game's process is gone.</summary>
public readonly record struct GameStopped();

/// <summary>The game's build, as the first line of its log names it.</summary>
public readonly record struct BuildNamed(string? Build);

/// <summary>The player joined a server, which starts a session, at the time the game gave it.</summary>
public readonly record struct ServerJoined(DateTimeOffset Time);

/// <summary>The loading screen closed and the player is in the universe.</summary>
/// <param name="Spawn">The place the player came into the universe; null when the line names none.</param>
public readonly record struct InUniverse(DateTimeOffset Time, string? Spawn = null);

/// <summary>The player left the server, which ends the session as <see cref="SessionEnds.Left"/>.</summary>
public readonly record struct ServerLeft(DateTimeOffset Time);

/// <summary>The game quits, which ends the session as <see cref="SessionEnds.Quit"/>.</summary>
public readonly record struct GameQuit(DateTimeOffset Time);

/// <summary>The player crossed into or out of an armistice zone.</summary>
/// <param name="Inside">Whether the player is now inside it.</param>
public readonly record struct ArmisticeCrossed(bool Inside, DateTimeOffset Time);

/// <summary>The player crossed into or out of monitored space.</summary>
/// <param name="Inside">Whether the player is now inside it.</param>
public readonly record struct MonitoredCrossed(bool Inside, DateTimeOffset Time);

/// <summary>The player entered a jurisdiction, which is only ever entered.</summary>
/// <param name="Jurisdiction">The jurisdiction's name, as the log gives it.</param>
public readonly record struct JurisdictionEntered(DateTimeOffset Time, string? Jurisdiction);

/// <summary>A quantum target was set.</summary>
/// <param name="Destination">Its destination; null when the line names none.</param>
public readonly record struct QuantumTargeted(DateTimeOffset Time, string? Destination);

/// <summary>The player's ship worked out a route from where it is.</summary>
/// <param name="Start">The route's start, a display name as the starmap shows it; null when the line names none.</param>
public readonly record struct RouteCalculated(DateTimeOffset Time, string? Start);

/// <summary>A quantum jump arrived, which names no place.</summary>
public readonly record struct QuantumArrived(DateTimeOffset Time);

/// <summary>The player called a ship to a hangar or pad.</summary>
public readonly record struct ShipCalled(DateTimeOffset Time);

/// <summary>
/// What the player and the ship are, when it differs from the last time (docs/ledger.md "The Context"). A value is
/// null when it is not known.
/// </summary>
/// <param name="Seat">The movement state, as the game names it: <c>SEATED</c>.</param>
/// <param name="Role">The crew role, the same way: <c>PILOT</c>.</param>
/// <param name="Ship">The ship's class, never the instance's name (DATA-4).</param>
/// <param name="Landed">Whether the ship is landed, as the game says it at once, before it has held.</param>
/// <param name="Power">Whether the ship's power is on.</param>
public readonly record struct ShipFacts(string? Seat, string? Role, string? Ship, bool? Landed, bool? Power, DateTimeOffset Time);

/// <summary>The contract the player tracks, or null for none, at the time the game said it.</summary>
public readonly record struct ContractTracked(ContractFacts? Contract, DateTimeOffset Time);

/// <summary>The telemetry stream answered, or ended.</summary>
public readonly record struct StreamChanged(bool Up);

/// <summary>The balance changed, or turned unknown (null).</summary>
public readonly record struct BalanceRead(Sample? Value);

/// <summary>A fuel changed, or turned unknown (null).</summary>
public readonly record struct FuelRead(FuelKind Fuel, Sample? Value);

/// <summary>
/// The game says a contract is accepted: the player takes it, or the game announces again one already held (docs/ledger-runs.md "A Contract").
/// The title is not carried, so that it can't be written.
/// </summary>
/// <param name="Contract">The contract's ID; null when the line gives no valid one.</param>
public readonly record struct ContractAccepted(DateTimeOffset Time, Guid? Contract);

/// <summary>A contract ended, and how (docs/ledger-runs.md "A Contract").</summary>
/// <param name="Contract">The contract's ID; null when the line gives no valid one.</param>
public readonly record struct ContractEnded(DateTimeOffset Time, Guid? Contract, ContractEnding End);

/// <summary>
/// An objective's marker names a contract's definition and the definition's ID (docs/ledger-runs.md "A Contract" and "A Contract's Faction"). Each value is
/// null when the line gives no valid one.
/// </summary>
public readonly record struct ObjectiveMarked(DateTimeOffset Time, Guid? Contract, string? Definition, Guid? DefinitionId);

/// <summary>
/// A shop confirmed the player's purchase (docs/ledger.md "The Log's Other Records"). Each value is null when the line
/// gives no valid one.
/// </summary>
/// <param name="Shop">The shop's internal name.</param>
/// <param name="Item">The item's class name, which names its record in the game's archive.</param>
/// <param name="Quantity">How many.</param>
/// <param name="ClientPrice">The price the client sent, the unit's or the whole purchase's, as the game wrote it.</param>
public readonly record struct Purchased(DateTimeOffset Time, string? Shop, string? Item, int? Quantity, decimal? ClientPrice);

/// <summary>The player received a blueprint.</summary>
/// <param name="Item">The item's display name, as the notification gives it; null when it gives no valid one.</param>
public readonly record struct BlueprintReceived(DateTimeOffset Time, string? Item);

/// <summary>The player's own ship was destroyed. No ID or name is carried (DATA-4).</summary>
/// <param name="ShipClass">The ship's class; null when the line gives no valid one.</param>
/// <param name="Reason">Why, as the game names it (<c>Combat</c>, <c>Collision</c>); null when the line gives no valid one.</param>
public readonly record struct ShipLost(DateTimeOffset Time, string? ShipClass, string? Reason);

/// <summary>The player destroyed a ship that was not their own. No ID or name is carried (DATA-4).</summary>
/// <param name="ShipClass">The class of the ship destroyed; null when the line gives no valid one.</param>
public readonly record struct ShipKilled(DateTimeOffset Time, string? ShipClass);

/// <summary>The game confirmed the player's claim of a ship, which names no ship and no price.</summary>
public readonly record struct Claimed(DateTimeOffset Time);

/// <summary>How a contract ended: each is a state of the <c>contract</c> record (docs/ledger-runs.md "A Contract").</summary>
public enum ContractEnding
{
    Completed,

    Failed,

    Abandoned,

    /// <summary>An end of no known kind, <c>Deactivate</c> among them.</summary>
    Ended,
}
