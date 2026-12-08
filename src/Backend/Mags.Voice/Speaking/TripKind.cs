using Mags.GameState;

namespace Mags.Voice.Speaking;

/// <summary>
/// The fuel the next leg usually takes, for one kind of fuel, and what the tank would hold after it, as fractions: the
/// median of the route's legs and what is left after it, and the most one used and what is left after that. What is
/// left is below 0 when the tank would run dry.
/// </summary>
/// <param name="Legs">How many legs of the route in this ship the figures are drawn from.</param>
public sealed record TripKind(FuelKind Kind, int Legs, double Median, double Most, double LeftAfterMedian, double LeftAfterMost);
