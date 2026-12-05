namespace Quartermaster.GameState;

/// <summary>
/// The kinds of fuel a ship's tanks hold (docs/ledger-legs.md "The Ship's Fuel"), in Core, so that the ledger, the callouts
/// and the reports share one type, and a kind is a string only where it is written as text.
/// </summary>
public enum FuelKind
{
    Hydrogen,

    Quantum,
}
