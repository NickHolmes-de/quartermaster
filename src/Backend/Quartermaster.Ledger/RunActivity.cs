namespace Quartermaster.Ledger;

/// <summary>
/// The activity a run is of (docs/ledger-runs.md "The Activities"), typed in memory. Each value carries the name the ledger's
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
