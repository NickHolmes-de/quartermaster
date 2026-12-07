namespace Quartermaster.Ledger;

/// <summary>The kinds of running cost (docs/ledger-runs.md "Running Costs").</summary>
public static class RunningCosts
{
    public const string Fuel = "fuel";
    public const string Ammunition = "ammunition";
    public const string Repair = "repair";
    public const string Claim = "claim";
    public const string Unknown = "unknown";
}
