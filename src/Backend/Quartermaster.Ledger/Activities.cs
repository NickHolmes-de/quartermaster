namespace Quartermaster.Ledger;

/// <summary>The activities a run is of (docs/ledger-runs.md "The Activities").</summary>
public static class Activities
{
    public const string Contract = "contract";
    public const string Trade = "trade";
    public const string Mining = "mining";
    public const string Salvage = "salvage";

    public static IReadOnlyList<string> All { get; } = [Contract, Trade, Mining, Salvage];
}
