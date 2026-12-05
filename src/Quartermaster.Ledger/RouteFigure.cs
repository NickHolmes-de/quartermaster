namespace Quartermaster.Ledger;

/// <summary>The figures of one route in one ship (docs/ledger-legs.md "Routes").</summary>
/// <param name="Legs">How many legs that count it has.</param>
/// <param name="Kinds">For each kind of fuel any of its legs has a figure for, hydrogen first.</param>
/// <param name="Versions">The game's versions its legs were flown on, oldest first, when there are more than one; else empty.</param>
public sealed record RouteFigure(string Ship, string From, string To, int Legs, IReadOnlyList<KindFigure> Kinds, IReadOnlyList<string> Versions);
