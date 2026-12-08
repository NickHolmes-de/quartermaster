namespace Mags.Ledger;

/// <summary>
/// The earnings panel's figures now (docs/overlay.md "Earnings"), each null when it has none, worked out by
/// <see cref="LedgerEarnings.Now"/>.
/// </summary>
/// <param name="RatePerHour">This session's aUEC per hour, rounded to 100; below 0 when the session is down.</param>
/// <param name="Open">The open run started last.</param>
/// <param name="Last">The last run closed in this session.</param>
public sealed record EarningsNow(long? RatePerHour, OpenRunNow? Open, LastRunNow? Last)
{
    /// <summary>No figure at all, as with no session going on.</summary>
    public static EarningsNow None { get; } = new(null, null, null);
}

/// <summary>An open run: its activity, its costs so far as a positive amount, and its age in whole minutes.</summary>
public sealed record OpenRunNow(RunActivity Activity, long Spent, int Minutes);

/// <summary>A closed run: its activity and its profit, below 0 for a loss.</summary>
public sealed record LastRunNow(RunActivity Activity, long Profit);
