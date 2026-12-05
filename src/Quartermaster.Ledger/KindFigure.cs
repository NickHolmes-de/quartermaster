using Quartermaster.GameState;

namespace Quartermaster.Ledger;

/// <summary>The fuel of one kind a route's legs used, as fractions of the tank.</summary>
/// <param name="Legs">How many legs have a figure of this kind.</param>
/// <param name="Used">Each leg's fuel used, smallest first.</param>
/// <param name="Spread">Their median and quartiles, with at least four legs; with fewer, <paramref name="Used"/> is shown instead.</param>
public sealed record KindFigure(FuelKind Kind, int Legs, IReadOnlyList<double> Used, Spread? Spread);
