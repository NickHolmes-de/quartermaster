namespace Quartermaster.Ledger;

/// <summary>What the fuel report holds (docs/ledger-measures.md "Fuel Between Stops").</summary>
/// <param name="Legs">Every leg, by its departure.</param>
/// <param name="Routes">By ship, then each route with its return beside it.</param>
/// <param name="Unnamed">The legs spoiled only by a stop with no name, listed with their fuel used and in no route's figure.</param>
/// <param name="Spoiled">How many legs each other reason spoiled, in the order of <see cref="LegSpoiler"/>; a reason that spoiled none is left out.</param>
public sealed record LegReport(
    IReadOnlyList<Leg> Legs,
    IReadOnlyList<RouteFigure> Routes,
    IReadOnlyList<SpoiledLeg> Unnamed,
    IReadOnlyList<(LegSpoiler Reason, int Legs)> Spoiled);
