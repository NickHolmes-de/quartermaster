namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// The contract the player tracks, on 5.0 (docs/ledger-runs.md "A Contract"): its title and giver as the game names
/// them, and its objectives done and their total, each null where the stream does not send it. It is a value, so
/// that a frame's facts cost no allocation.
/// </summary>
public readonly record struct TrackedContract(string Title, string? Issuer, int? Done, int? Total);
