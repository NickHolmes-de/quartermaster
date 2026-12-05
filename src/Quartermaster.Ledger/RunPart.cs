namespace Quartermaster.Ledger;

/// <summary>
/// The part an entry has in a run, typed in memory, with the name a label writes (<see cref="RunParts"/>). The constructor
/// is private, so that the set is closed.
/// </summary>
public sealed class RunPart
{
    public static RunPart Earning { get; } = new(RunParts.Earning, isCost: false);

    public static RunPart Cost { get; } = new(RunParts.Cost, isCost: true);

    /// <summary>The refinery's fee, for mining: a cost that ends a mining run's work.</summary>
    public static RunPart Refining { get; } = new(RunParts.Refining, isCost: true);

    private RunPart(string name, bool isCost)
    {
        Name = name;
        IsCost = isCost;
    }

    /// <summary>The part as a label writes it.</summary>
    public string Name { get; }

    /// <summary>Whether the part is one of the run's costs, which <see cref="LedgerRun.Costs"/> counts.</summary>
    public bool IsCost { get; }

    public override string ToString() => Name;
}
