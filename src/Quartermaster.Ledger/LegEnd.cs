namespace Quartermaster.Ledger;

/// <summary>One end of a leg: a stop's departure or arrival.</summary>
/// <param name="Name">The stop's name, as the game writes it; null when it has none (docs/ledger-legs.md "A Stop's Name").</param>
/// <param name="Hydrogen">The hydrogen in the tank, as a fraction; null with no reading.</param>
/// <param name="Quantum">The quantum fuel in the tank, as a fraction; null with no reading.</param>
public sealed record LegEnd(DateTimeOffset Time, string? Name, double? Hydrogen, double? Quantum);
