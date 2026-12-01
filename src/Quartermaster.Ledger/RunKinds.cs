namespace Quartermaster.Ledger;

/// <summary>
/// The activity a run is of (docs/ledger.md "The Activities"), typed in memory. Each value carries the name the ledger's
/// JSON and the reports write (<see cref="Activities"/>), so that no switch maps a value to its name, and a new value
/// can't be made without one. The constructor is private, so that the set is closed.
/// </summary>
public sealed class RunActivity
{
    public static RunActivity Contract { get; } = new(Activities.Contract);

    public static RunActivity Trade { get; } = new(Activities.Trade);

    public static RunActivity Mining { get; } = new(Activities.Mining);

    public static RunActivity Salvage { get; } = new(Activities.Salvage);

    /// <summary>Every activity, in the order of <see cref="Activities.All"/>.</summary>
    public static IReadOnlyList<RunActivity> All { get; } = [Contract, Trade, Mining, Salvage];

    private RunActivity(string name) => Name = name;

    /// <summary>The activity as the ledger's JSON and the reports write it.</summary>
    public string Name { get; }

    /// <summary>The activity a label names, or null for a name that is none.</summary>
    public static RunActivity? FromName(string? name) => All.FirstOrDefault(activity => activity.Name == name);

    public override string ToString() => Name;
}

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

/// <summary>
/// The kind of a ship's running cost (docs/ledger.md "Running Costs"), typed in memory, with the name the ledger's JSON
/// and the reports write (<see cref="RunningCosts"/>). The constructor is private, so that the set is closed.
/// </summary>
public sealed class RunningCostKind
{
    public static RunningCostKind Fuel { get; } = new(RunningCosts.Fuel);

    public static RunningCostKind Ammunition { get; } = new(RunningCosts.Ammunition);

    public static RunningCostKind Repair { get; } = new(RunningCosts.Repair);

    public static RunningCostKind Unknown { get; } = new(RunningCosts.Unknown);

    /// <summary>Every kind, in the order the reports give them.</summary>
    public static IReadOnlyList<RunningCostKind> All { get; } = [Fuel, Ammunition, Repair, Unknown];

    private RunningCostKind(string name) => Name = name;

    /// <summary>The kind as the ledger's JSON and the reports write it.</summary>
    public string Name { get; }

    /// <summary>The kind a label names, with a name that is none taken as <see cref="Unknown"/>.</summary>
    public static RunningCostKind FromName(string? name) => All.FirstOrDefault(kind => kind.Name == name) ?? Unknown;

    public override string ToString() => Name;
}
