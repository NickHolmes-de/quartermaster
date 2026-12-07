namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// What a frame says that the signals and readings do not: the movement state and the crew role under the names
/// the game gives them, the ship's class, whether it is landed, and whether its power is on. The ledger keeps
/// these (docs/ledger.md "The Context"). A value is null when it is not known: the part is not sent, or the
/// field is at its default and so means nothing for an enum or a string. A flag in a part that is sent is
/// <c>false</c> when it is missing, as everywhere in the stream (docs/telemetry-stream.md "What the Stream Holds").
/// </summary>
/// <param name="Seat">The movement state, as the game names it without the enum's prefix: <c>SEATED</c>.</param>
/// <param name="Role">The crew role, the same way: <c>PILOT</c>.</param>
/// <param name="Ship">The ship's class, such as <c>AEGS_Example</c>; never the instance's name (DATA-4).</param>
/// <param name="Landed">The ship's <c>is_landed</c>, while the ship is sent.</param>
/// <param name="Power">The ship's powerplants, while the ship is sent.</param>
/// <param name="Contract">The tracked contract, on a build whose stream has one; null for none.</param>
public readonly record struct FrameFacts(string? Seat, string? Role, string? Ship, bool? Landed, bool? Power, TrackedContract? Contract = null);
