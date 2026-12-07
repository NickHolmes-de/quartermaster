using Quartermaster.GameState;

namespace Quartermaster.Ledger;

/// <summary>A leg that counts: one ship, piloted, between two named stops, watched and not refilled on the way.</summary>
/// <param name="Ship">The ship's class.</param>
/// <param name="From">The departure's stop.</param>
/// <param name="To">The arrival's stop.</param>
/// <param name="Version">The game's version it was flown on, as <c>4.10</c>; null when the record names none.</param>
/// <param name="Hydrogen">The hydrogen it used, as a fraction of the tank; null with no reading at either end.</param>
/// <param name="Quantum">The quantum fuel it used, the same way.</param>
internal sealed record CountedLeg(string Ship, string From, string To, string? Version, LegEnd Departure, LegEnd Arrival, double? Hydrogen, double? Quantum)
{
    /// <summary>The fuel of one kind it used, as a fraction of the tank; null with no reading.</summary>
    public double? Used(FuelKind kind) => kind == FuelKind.Hydrogen ? Hydrogen : Quantum;
}

/// <summary>A leg that is in no route's figure, for <paramref name="Reason"/>.</summary>
/// <param name="Ship">The ship's class at the departure; null when it was not known.</param>
/// <param name="Version">The game's version it was flown on, as <c>4.10</c>; null when the record names none.</param>
/// <param name="Arrival">The next stop's arrival; null for a leg cut short.</param>
/// <param name="Hydrogen">The hydrogen it used, as a fraction of the tank; null with no reading at either end.</param>
/// <param name="Quantum">The quantum fuel it used, the same way.</param>
public sealed record SpoiledLeg(LegSpoiler Reason, string? Ship, string? Version, LegEnd Departure, LegEnd? Arrival, double? Hydrogen, double? Quantum)
{
    /// <summary>The fuel of one kind it used, as a fraction of the tank; null with no reading.</summary>
    public double? Used(FuelKind kind) => kind == FuelKind.Hydrogen ? Hydrogen : Quantum;
}

/// <summary>A leg: travel from one stop to the next (docs/ledger-legs.md "How a Leg Is Made"), that counts or is spoiled.</summary>
public union Leg(CountedLeg, SpoiledLeg)
{
    /// <summary>The ship's class at the departure; null when it was not known.</summary>
    public string? Ship => this switch
    {
        CountedLeg counted => counted.Ship,
        SpoiledLeg spoiled => spoiled.Ship,
    };

    /// <summary>The game's version it was flown on, as <c>4.10</c>; null when the record names none.</summary>
    public string? Version => this switch
    {
        CountedLeg counted => counted.Version,
        SpoiledLeg spoiled => spoiled.Version,
    };

    public LegEnd Departure => this switch
    {
        CountedLeg counted => counted.Departure,
        SpoiledLeg spoiled => spoiled.Departure,
    };

    /// <summary>The next stop's arrival; null for a leg cut short.</summary>
    public LegEnd? Arrival => this switch
    {
        CountedLeg counted => counted.Arrival,
        SpoiledLeg spoiled => spoiled.Arrival,
    };

    /// <summary>The hydrogen it used, as a fraction of the tank; null with no reading at either end.</summary>
    public double? Hydrogen => this switch
    {
        CountedLeg counted => counted.Hydrogen,
        SpoiledLeg spoiled => spoiled.Hydrogen,
    };

    /// <summary>The quantum fuel it used, the same way.</summary>
    public double? Quantum => this switch
    {
        CountedLeg counted => counted.Quantum,
        SpoiledLeg spoiled => spoiled.Quantum,
    };

    /// <summary>What spoils it; null for a leg that counts.</summary>
    public LegSpoiler? Spoiled => this switch
    {
        CountedLeg => null,
        SpoiledLeg spoiled => spoiled.Reason,
    };

    /// <summary>The fuel of one kind it used, as a fraction of the tank; null with no reading.</summary>
    public double? Used(FuelKind kind) => kind == FuelKind.Hydrogen ? Hydrogen : Quantum;
}
