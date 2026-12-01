namespace Quartermaster.GameState;

/// <summary>
/// The kinds of fuel a ship's tanks hold (docs/ledger.md "The Ship's Fuel"), in Core, so that the ledger, the callouts
/// and the reports share one type, and a kind is a string only where it is written as text.
/// </summary>
public enum FuelKind
{
    Hydrogen,

    Quantum,
}

/// <summary>The kinds of fuel, in the order the reports give them, and each one's name as text.</summary>
public static class FuelKinds
{
    /// <summary>Every kind, hydrogen first.</summary>
    public static IReadOnlyList<FuelKind> All { get; } = [FuelKind.Hydrogen, FuelKind.Quantum];

    extension(FuelKind kind)
    {
        /// <summary>The kind as the report and the LLM's tools write it: <c>hydrogen</c> or <c>quantum</c>.</summary>
        public string Name => kind == FuelKind.Hydrogen ? "hydrogen" : "quantum";
    }
}
