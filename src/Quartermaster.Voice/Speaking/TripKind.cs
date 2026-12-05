using Quartermaster.GameState;

namespace Quartermaster.Voice.Speaking;

/// <summary>
/// What the tank would hold after the next leg, for one kind of fuel, as fractions: after the median of the route's
/// legs, and after the one that used the most. Below 0 when the tank would run dry.
/// </summary>
public sealed record TripKind(FuelKind Kind, double LeftAfterMedian, double LeftAfterMost);
