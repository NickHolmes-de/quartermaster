namespace Quartermaster.Ledger;

/// <summary>What the game shows now for the next trip: the ship, the stop, the target, the fuel in the tank, the jurisdiction and the route's start.</summary>
/// <param name="Ship">The ship's class while the player sits in it; null on foot or when not known.</param>
/// <param name="Pilot">Whether the player sits in it as its pilot.</param>
/// <param name="Stop">The stop the ship is at, named as a stop is on 4.10: the destination of the last jump's arrival in this session; null with none.</param>
/// <param name="Target">The quantum target's destination while one is set, until the jump arrives; null with none, or one with no name.</param>
/// <param name="Hydrogen">The hydrogen in the tank, as a fraction; null with no reading.</param>
/// <param name="Quantum">The quantum fuel in the tank, as a fraction; null with no reading.</param>
/// <param name="Jurisdiction">The name of the jurisdiction <c>Game.log</c> last said the player entered in this session; null with none.</param>
/// <param name="Landed">Whether the ship the player sits in has landed, by the frame's flag as it is, not held for 2 s as the ledger's is, so that the callouts see a landing at once; false with no ship.</param>
/// <param name="Start">The start of the last route line in this session, a display name, until a jump arrives; null with none, or one with no name. A start that is set is newer than the stop (docs/locations.md "Where the Player Is").</param>
/// <param name="HydrogenSeen">Whether the hydrogen has been above 0 since the player sat down, the ledger's rule for a fuel that is a reading (docs/ledger-legs.md "The Ship's Fuel").</param>
/// <param name="QuantumSeen">The same for the quantum fuel, which 4.10 never sends.</param>
public sealed record TripNow(string? Ship, bool Pilot, string? Stop, string? Target, double? Hydrogen, double? Quantum, string? Jurisdiction = null, bool Landed = false, string? Start = null, bool HydrogenSeen = false, bool QuantumSeen = false);
