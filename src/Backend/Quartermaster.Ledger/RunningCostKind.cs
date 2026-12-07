namespace Quartermaster.Ledger;

/// <summary>
/// The kind of a ship's running cost (docs/ledger-runs.md "Running Costs"), typed in memory, with the name the ledger's JSON
/// and the reports write (<see cref="RunningCosts"/>). The constructor is private, so that the set is closed.
/// </summary>
public sealed class RunningCostKind
{
    public static RunningCostKind Fuel { get; } = new(RunningCosts.Fuel);

    public static RunningCostKind Ammunition { get; } = new(RunningCosts.Ammunition);

    public static RunningCostKind Repair { get; } = new(RunningCosts.Repair);

    /// <summary>A claim's fee, which only the rules give (docs/ledger-runs.md "The Claim's Debit").</summary>
    public static RunningCostKind Claim { get; } = new(RunningCosts.Claim);

    public static RunningCostKind Unknown { get; } = new(RunningCosts.Unknown);

    /// <summary>Every kind, in the order the reports give them.</summary>
    public static IReadOnlyList<RunningCostKind> All { get; } = [Fuel, Ammunition, Repair, Claim, Unknown];

    private RunningCostKind(string name) => Name = name;

    /// <summary>The kind as the ledger's JSON and the reports write it.</summary>
    public string Name { get; }

    /// <summary>
    /// The kind a label names, with a name that is none taken as <see cref="Unknown"/>. A label never names
    /// <see cref="Claim"/>, which only the rules give, so that name is taken as <see cref="Unknown"/> too.
    /// </summary>
    public static RunningCostKind FromName(string? name) => All.FirstOrDefault(kind => kind != Claim && kind.Name == name) ?? Unknown;

    public override string ToString() => Name;
}
