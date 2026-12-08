using Mags.Ledger;
using Mags.Protocol;

namespace Mags.Labelling;

/// <summary>What a listed ID stands for, with the answers it may be given (LOCAL-16).</summary>
internal closed record LabelTarget
{
    /// <summary>A kind of entry, answered whole.</summary>
    public sealed record Kind(EntryKind Of) : LabelTarget;

    /// <summary>One entry of a kind, or one running cost of unknown kind, answered for itself.</summary>
    public sealed record Entry(LedgerEntry Of, IReadOnlyList<LabelChoice> Offered) : LabelTarget;

    /// <summary>The answers offered for it.</summary>
    public IReadOnlyList<LabelChoice> Choices => this switch
    {
        Kind { Of.Credit: true } => LabelChoices.Credit,
        Kind => LabelChoices.Debit,
        Entry entry => entry.Offered,
    };

    /// <summary>The label <paramref name="choice"/> makes for it, made at <paramref name="time"/>.</summary>
    public LedgerRecord Label(DateTimeOffset time, LabelChoice choice) => this switch
    {
        Kind kind => LedgerRecord.Label(time, LabelChoiceAnswers.Of(choice), kind.Of),
        Entry entry => LedgerRecord.Label(time, LabelChoiceAnswers.Of(choice), entry.Of),
    };
}

/// <summary>
/// The report window's list of the entries the rules can't place (docs/ledger-runs.md "The Question"), worked out as
/// <c>mags label</c> asks them: each kind with its entries, the one with the most first, then the running costs of
/// unknown kind by stop. Each kind, entry and charge gets an ID, and what it stands for is kept beside the message, so that
/// an answer names only what was listed. A list that would pass the pipe's bound is cut at its last entries.
/// </summary>
internal static class UnplacedListing
{
    /// <summary>The list as the window is sent it, and what each of its IDs stands for.</summary>
    public static (AppMessage.UnplacedEntries Message, IReadOnlyDictionary<int, LabelTarget> Targets) Of(
        IReadOnlyList<LedgerRecord> records,
        TimeZoneInfo local,
        int listing,
        int bound = MessageLength.Max)
    {
        var set = LedgerRuns.Derive(records);
        var targets = new Dictionary<int, LabelTarget>();
        var kinds = new List<UnplacedKind>();
        foreach (var group in set.Unplaced
            .GroupBy(placed => EntryKind.Of(placed.Entry))
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Min(placed => placed.Entry.Time)))
        {
            var kindId = targets.Count;
            targets[kindId] = new LabelTarget.Kind(group.Key);
            var offered = group.Key.Credit ? LabelChoices.Credit : LabelChoices.Debit;
            var entries = new List<UnplacedEntry>();
            foreach (var placed in group.OrderBy(placed => placed.Entry.Time))
            {
                var id = targets.Count;
                targets[id] = new LabelTarget.Entry(placed.Entry, offered);
                entries.Add(new UnplacedEntry(id, LabelCommand.Describe(placed.Entry, local)));
            }

            kinds.Add(new UnplacedKind(kindId, group.Key.Credit, LabelCommand.Describe(group.Key), entries.Count, entries));
        }

        var stops = new List<UnknownCharges>();
        foreach (var stop in LedgerStops.Of(set.RunningCosts.Where(cost => cost.Kind == RunningCostKind.Unknown)))
        {
            var charges = new List<UnplacedEntry>();
            foreach (var charge in stop)
            {
                var id = targets.Count;
                targets[id] = new LabelTarget.Entry(charge.Entry, LabelChoices.Charge);
                charges.Add(new UnplacedEntry(id, LabelCommand.Describe(charge.Entry, local)));
            }

            stops.Add(new UnknownCharges(LabelCommand.StopWords(stop, local), charges));
        }

        return (Fit(new AppMessage.UnplacedEntries(listing, kinds, stops, 0), bound), targets);
    }

    /// <summary>
    /// The list as it is, when it fits the bound, or cut to the most of its entries and charges, in order, that fit, a
    /// kind or a stop left with none left out, found by halving as a report page is (<see cref="Reports.ReportPages.Fit"/>).
    /// The IDs cut stay valid, since what they stand for is unchanged.
    /// </summary>
    internal static AppMessage.UnplacedEntries Fit(AppMessage.UnplacedEntries list, int bound = MessageLength.Max)
    {
        if (MessageLength.Of(list) <= bound)
        {
            return list;
        }

        var total = list.Kinds.Sum(kind => kind.Entries.Count) + list.Stops.Sum(stop => stop.Charges.Count);
        var (fits, fails) = (0, total);
        while (fails - fits > 1)
        {
            var middle = fits + ((fails - fits) / 2);
            if (MessageLength.Of(Cut(list, middle, total)) <= bound)
            {
                fits = middle;
            }
            else
            {
                fails = middle;
            }
        }

        return Cut(list, fits, total);
    }

    private static AppMessage.UnplacedEntries Cut(AppMessage.UnplacedEntries list, int kept, int total)
    {
        var left = kept;
        var kinds = new List<UnplacedKind>();
        foreach (var kind in list.Kinds)
        {
            var entries = kind.Entries.Take(left).ToList();
            left -= entries.Count;
            if (entries.Count > 0)
            {
                kinds.Add(kind with { Entries = entries });
            }
        }

        var stops = new List<UnknownCharges>();
        foreach (var stop in list.Stops)
        {
            var charges = stop.Charges.Take(left).ToList();
            left -= charges.Count;
            if (charges.Count > 0)
            {
                stops.Add(stop with { Charges = charges });
            }
        }

        return list with { Kinds = kinds, Stops = stops, LeftOut = total - kept };
    }
}
