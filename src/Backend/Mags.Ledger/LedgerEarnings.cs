namespace Mags.Ledger;

/// <summary>
/// The earnings panel's figures (docs/overlay.md "Earnings", docs/ledger-measures.md "This Session's Earnings"), worked
/// out in code from the same derivation as the report (<c>CLAUDE.md</c> "Ground Rules"): this session's aUEC per hour,
/// this session's open run started last, and the last run closed in this session.
/// </summary>
public static class LedgerEarnings
{
    /// <summary>How long a session runs before its rate is given, so that one early sale doesn't show as a wild rate.</summary>
    public static readonly TimeSpan RateFrom = TimeSpan.FromMinutes(15);

    /// <summary>What the rate is rounded to, in aUEC an hour.</summary>
    public const long RateStep = 100;

    /// <summary>
    /// The figures at <paramref name="now"/> for the session the player is in, named by its start, <paramref
    /// name="session"/>, as the recorder holds it (<see cref="Recorder.Session"/>); with none, or one the records don't
    /// hold, there is no figure.
    /// </summary>
    /// <param name="report">The report worked out from the records, whose runs and entries the figures take.</param>
    public static EarningsNow Now(MoneyReport report, DateTimeOffset? session, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (session is not { } start || report.Sessions.LastOrDefault(s => s.Start == start) is not { } current)
        {
            return EarningsNow.None;
        }

        return new EarningsNow(Rate(report, current, now), Open(report, current, now), Last(report, current, now));
    }

    /// <summary>
    /// This session's aUEC per hour: its watched entries so far, all but the spending kept apart, over its time in the
    /// universe so far less the spans the app was not watching, from <see cref="RateFrom"/> in, rounded to <see
    /// cref="RateStep"/> half away from zero; null before then. An unwatched change is left out, since when it was made
    /// is not known, and so is the time it was made in, so that the rate is what the watched time earned.
    /// </summary>
    private static long? Rate(MoneyReport report, LedgerSession session, DateTimeOffset now)
    {
        if (session.InGame is not { } inGame || now <= inGame)
        {
            return null;
        }

        var unwatched = session.Gaps.Sum(gap => Overlap(gap.From, gap.To, inGame, now).Ticks);
        var watched = now - inGame - TimeSpan.FromTicks(unwatched);
        if (watched < RateFrom)
        {
            return null;
        }

        // By identity, since two entries alike in every field are still two entries, of which one may be kept apart.
        var spentApart = new HashSet<LedgerEntry>(
            report.Set.Apart.Where(apart => apart.Entry.Amount < 0).Select(apart => apart.Entry),
            ReferenceEqualityComparer.Instance);
        var total = report.Set.Entries
            .Where(entry => entry.IsWatched && entry.Session == session.Start && entry.Time <= now && !spentApart.Contains(entry))
            .Sum(entry => entry.Amount);
        var rate = total / watched.TotalHours;
        return (long)Math.Round(rate / RateStep, MidpointRounding.AwayFromZero) * RateStep;
    }

    /// <summary>
    /// The open run started last of those with an entry in this session, as the report shows an open run: its costs so
    /// far and its age from its first entry. A run left open in an earlier session shows again from its next entry, so
    /// that one abandoned long ago never sits on the panel.
    /// </summary>
    private static OpenRunNow? Open(MoneyReport report, LedgerSession session, DateTimeOffset now)
    {
        if (report.OpenRuns
                .Where(run => run.Entries.Any(entry => entry.Entry.Session == session.Start))
                .OrderByDescending(run => run.Start)
                .FirstOrDefault() is not { } run)
        {
            return null;
        }

        var age = run.Entries.Count > 0 && now > run.Entries[0].Entry.Time ? now - run.Entries[0].Entry.Time : TimeSpan.Zero;
        return new OpenRunNow(run.Activity, run.Costs, (int)Math.Min(age.TotalMinutes, int.MaxValue));
    }

    /// <summary>The last run whose work ended in this session, with its profit.</summary>
    private static LastRunNow? Last(MoneyReport report, LedgerSession session, DateTimeOffset now) =>
        report.Runs
            .Where(figure => figure.Run.WorkEnd is { } end && end >= session.Start && end <= now)
            .OrderByDescending(figure => figure.Run.WorkEnd)
            .Select(figure => new LastRunNow(figure.Run.Activity, figure.Profit))
            .FirstOrDefault();

    private static TimeSpan Overlap(DateTimeOffset from, DateTimeOffset to, DateTimeOffset start, DateTimeOffset end)
    {
        var overlap = (to < end ? to : end) - (from > start ? from : start);
        return overlap > TimeSpan.Zero ? overlap : TimeSpan.Zero;
    }
}
