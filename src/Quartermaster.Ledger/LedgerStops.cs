namespace Quartermaster.Ledger;

/// <summary>
/// Groups running costs into the stops they were charged at (docs/ledger-runs.md "The Question"), so that the label
/// command asks about them stop by stop: the charges at a stop look alike to the context.
/// </summary>
public static class LedgerStops
{
    /// <summary>The longest time between two running costs for them to be charges of one stop.</summary>
    public static readonly TimeSpan SameStop = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The costs by stop, in time order: a charge belongs to the stop of the one before it when both are of one
    /// session and one ship, and it came at most <see cref="SameStop"/> after it.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<RunningCostOf>> Of(IEnumerable<RunningCostOf> costs)
    {
        var stops = new List<List<RunningCostOf>>();
        foreach (var cost in costs.OrderBy(cost => cost.Entry.Time))
        {
            if (stops.Count > 0 && stops[^1][^1] is var last
                && last.Entry.Session == cost.Entry.Session
                && last.Ship == cost.Ship
                && cost.Entry.Time - last.Entry.Time <= SameStop)
            {
                stops[^1].Add(cost);
            }
            else
            {
                stops.Add([cost]);
            }
        }

        return stops;
    }
}
