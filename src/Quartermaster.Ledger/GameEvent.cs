namespace Quartermaster.Ledger;

/// <summary>
/// Everything the recorder takes from the game, in the ledger's own types (ADR 0010, docs/ledger.md "What the
/// Recorder Takes From the Game"). Adapters in <c>App</c> translate each source into a case, so that the ledger
/// depends on no source, and a source that changes changes only its adapter.
/// </summary>
public union GameEvent(
    GameStarted,
    GameStopped,
    BuildNamed,
    SessionPhase,
    ZoneCrossed,
    QuantumJump,
    ShipCalled,
    ShipFacts,
    ContractTracked,
    StreamChanged,
    BalanceRead,
    FuelRead);

/// <summary>The game's process started.</summary>
/// <param name="ProcessStart">When the process started; null when it can't be read.</param>
/// <param name="Channel">The install's channel, such as <c>LIVE</c>; null when the folder isn't known.</param>
/// <param name="Version">The version of the game's executable; null when it can't be read.</param>
public readonly record struct GameStarted(DateTimeOffset? ProcessStart, string? Channel, string? Version);

/// <summary>The game's process is gone.</summary>
public readonly record struct GameStopped();

/// <summary>The game's build, as the first line of its log names it.</summary>
public readonly record struct BuildNamed(string? Build);

/// <summary>A step of the session's lifecycle, with the time the game gave it.</summary>
/// <param name="Spawn">The place the player came into the universe, for <see cref="PhaseKind.InGame"/>.</param>
public readonly record struct SessionPhase(PhaseKind Phase, DateTimeOffset Time, string? Spawn = null);

public enum PhaseKind
{
    /// <summary>The player joins a server.</summary>
    Joined,

    /// <summary>The player is in the universe.</summary>
    InGame,

    /// <summary>The player leaves the server.</summary>
    Left,

    /// <summary>The game quits.</summary>
    Quit,
}

public static class PhaseKinds
{
    /// <summary>How a session ends at <paramref name="phase"/>, as <c>session.end</c> writes it, or null for a phase that ends none.</summary>
    public static string? SessionEnd(this PhaseKind phase) => phase switch
    {
        PhaseKind.Left => SessionEnds.Left,
        PhaseKind.Quit => SessionEnds.Quit,
        _ => null,
    };
}

/// <summary>The player crossed into or out of a zone.</summary>
/// <param name="Inside">Whether the player is now inside it; always true for a jurisdiction, which is only entered.</param>
/// <param name="Jurisdiction">The jurisdiction's name, for <see cref="ZoneKind.Jurisdiction"/>.</param>
public readonly record struct ZoneCrossed(ZoneKind Zone, bool Inside, DateTimeOffset Time, string? Jurisdiction = null);

public enum ZoneKind
{
    Armistice,

    Monitored,

    Jurisdiction,
}

/// <summary>A quantum target was set, with its destination, or a jump arrived.</summary>
public readonly record struct QuantumJump(bool Arrived, DateTimeOffset Time, string? Destination = null);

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

/// <summary>A tracked contract: its title and giver as the game names them, and its objectives done and their total.</summary>
public sealed record ContractFacts(string Title, string? Issuer, int? Done, int? Total);

/// <summary>The telemetry stream answered, or ended.</summary>
public readonly record struct StreamChanged(bool Up);

/// <summary>The balance changed, or turned unknown (null).</summary>
public readonly record struct BalanceRead(Sample? Value);

/// <summary>A fuel changed, or turned unknown (null).</summary>
public readonly record struct FuelRead(FuelKind Fuel, Sample? Value);

public enum FuelKind
{
    Hydrogen,

    Quantum,
}

/// <summary>A number the game gave, and the time it gave it.</summary>
public readonly record struct Sample(double Number, DateTimeOffset Time);
