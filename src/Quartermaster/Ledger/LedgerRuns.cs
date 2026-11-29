namespace Quartermaster.Ledger;

/// <summary>An entry in a run, as its earning or as one of its activity's costs.</summary>
/// <param name="Activity">Its activity (<see cref="Activities"/>).</param>
/// <param name="Part">Its part (<see cref="RunParts"/>).</param>
/// <param name="Contract">For an entry of a contract, which one, where the records say.</param>
internal sealed record InRun(LedgerEntry Entry, string Activity, string Part, ContractKey? Contract = null);

/// <summary>
/// What pairs the records of one contract (docs/ledger.md "A Contract"): its ID where the source gives one, else its
/// title and issuer. Two keys are one contract when they are equal, so that the rule is in one place.
/// </summary>
/// <param name="Id">The contract's ID; null when the source gives none.</param>
/// <param name="Title">With no ID, its title; null otherwise.</param>
/// <param name="Issuer">With no ID, its issuer, where named; null otherwise.</param>
internal readonly record struct ContractKey(string? Id, string? Title, string? Issuer)
{
    /// <summary>The key of a contract with <paramref name="id"/>, or with none, <paramref name="title"/> and <paramref name="issuer"/>.</summary>
    public static ContractKey Of(string? id, string title, string? issuer) =>
        id is not null ? new(id, null, null) : new(null, title, issuer);
}

/// <summary>A ship's running cost, kept against the ship.</summary>
/// <param name="Kind">Its kind (<see cref="RunningCosts"/>).</param>
/// <param name="Ship">The ship it is kept against; null for no ship.</param>
internal sealed record RunningCostOf(LedgerEntry Entry, string Kind, string? Ship);

/// <summary>An entry of no activity: spending or income kept apart.</summary>
internal sealed record KeptApart(LedgerEntry Entry);

/// <summary>An entry no rule or label places, so it waits for the player's answer.</summary>
internal sealed record NotPlaced(LedgerEntry Entry);

/// <summary>An entry and where it stands (docs/ledger.md "How an Entry Is Placed"): each place with only its own fields.</summary>
internal union Placement(InRun, RunningCostOf, KeptApart, NotPlaced)
{
    public LedgerEntry Entry => this switch
    {
        InRun run => run.Entry,
        RunningCostOf cost => cost.Entry,
        KeptApart apart => apart.Entry,
        NotPlaced unplaced => unplaced.Entry,
    };
}

/// <summary>
/// A kind of entry (docs/ledger.md "The Question"): the entries alike in credit or debit and these fields of their
/// context, a field left out being part of the kind as unknown. The ship, the amount, the time and the place's names
/// are not, so that one answer covers a kind wherever and in whichever ship it comes.
/// </summary>
internal readonly record struct EntryKind(bool Credit, string? Seat, string? Role, bool? Landed, string? Armistice, string? Monitored, string? Mode)
{
    public static EntryKind Of(LedgerEntry entry) =>
        new(entry.IsCredit, entry.Context?.Seat, entry.Context?.Role, entry.Context?.Landed, entry.Context?.Armistice, entry.Context?.Monitored, entry.Context?.Mode);

    public static EntryKind Of(LedgerMatch match) =>
        new(match.Credit, match.Seat, match.Role, match.Landed, match.Armistice, match.Monitored, match.Mode);

    /// <summary>The fields a <c>label</c> record for the kind holds.</summary>
    public LedgerMatch ToMatch() =>
        new() { Credit = Credit, Seat = Seat, Role = Role, Landed = Landed, Armistice = Armistice, Monitored = Monitored, Mode = Mode };
}

/// <summary>A run: the entries of one activity, so that what it earned is set against what it cost.</summary>
/// <param name="Start">When its work began: a contract's taking or tracking, else implied (docs/ledger.md "The Activities").</param>
/// <param name="StartIsImplied">Whether <paramref name="Start"/> is implied and not recorded.</param>
/// <param name="WorkEnd">When its work ended; null for a run that has not ended.</param>
/// <param name="IsClosed">Whether it counts in the measures: it has an earning, or, for a contract, it has ended.</param>
/// <param name="Session">The session of its first entry.</param>
/// <param name="Contract">For a contract run, the contract's key, where the records name it.</param>
/// <param name="Title">The contract's title, where the records name it.</param>
/// <param name="Issuer">The faction that issued the contract, where the records name it.</param>
internal sealed record LedgerRun(
    string Activity,
    IReadOnlyList<InRun> Entries,
    DateTimeOffset Start,
    bool StartIsImplied,
    DateTimeOffset? WorkEnd,
    bool IsClosed,
    DateTimeOffset? Session,
    ContractKey? Contract,
    string? Title,
    string? Issuer)
{
    /// <summary>What the run earned, in aUEC.</summary>
    public long Earnings => Entries.Where(entry => entry.Part == RunParts.Earning).Sum(entry => entry.Entry.Amount);

    /// <summary>What the run's own costs came to, in aUEC, as a positive number.</summary>
    public long Costs => -Entries.Where(entry => entry.Part != RunParts.Earning).Sum(entry => entry.Entry.Amount);
}

/// <summary>What the ledger's entries come to: the runs, and each entry no run holds.</summary>
/// <param name="Runs">The runs, by the time of their first entry.</param>
/// <param name="RunningCosts">The ships' running costs, not yet counted against a run.</param>
/// <param name="Apart">Spending and income kept apart, by the player's label.</param>
/// <param name="Unplaced">The entries no rule or label places.</param>
/// <param name="Unwatched">The changes made while the app was not watching.</param>
/// <param name="LabelsNotFound">How many labels for one entry match no entry, by its time and amount.</param>
internal sealed record LedgerRunSet(
    IReadOnlyList<LedgerRun> Runs,
    IReadOnlyList<RunningCostOf> RunningCosts,
    IReadOnlyList<KeptApart> Apart,
    IReadOnlyList<NotPlaced> Unplaced,
    IReadOnlyList<LedgerEntry> Unwatched,
    int LabelsNotFound);

/// <summary>
/// Groups the ledger's entries into runs by the rules of docs/ledger.md "The Runs". It is derived at each load from
/// the raw records and the labels, so that a changed rule or a new label recomputes the whole history (DATA-10).
/// </summary>
internal static class LedgerRuns
{
    /// <summary>A reward within this long after a contract's completion is that contract's.</summary>
    public static readonly TimeSpan RewardWindow = TimeSpan.FromSeconds(10);

    public static LedgerRunSet Derive(IReadOnlyList<LedgerRecord> records)
    {
        var entries = LedgerEntries.Derive(records);
        var marks = ContractMarks(records);
        var completions = marks.Where(mark => mark.IsCompletion).OrderBy(mark => mark.Time).ToList();
        var entryLabels = new Dictionary<(DateTimeOffset Time, long Amount), LedgerRecord>();
        var kindLabels = new Dictionary<EntryKind, LedgerRecord>();
        foreach (var label in records.Where(record => record.Kind == LedgerKinds.Label))
        {
            // The newest answer wins: a later label for the same kind or entry replaces the earlier.
            if (label is { For: LabelFor.Entry, Entry: { } time, Amount: { } amount })
            {
                entryLabels[(time, amount)] = label;
            }
            else if (label is { For: LabelFor.Kind, Match: { } match })
            {
                kindLabels[EntryKind.Of(match)] = label;
            }
        }

        var inRuns = new List<InRun>();
        var running = new List<RunningCostOf>();
        var apart = new List<KeptApart>();
        var unplaced = new List<NotPlaced>();
        var unwatched = new List<LedgerEntry>();
        var found = 0;
        foreach (var entry in entries)
        {
            if (!entry.IsWatched)
            {
                unwatched.Add(entry);
                continue;
            }

            LedgerRecord? entryLabel = null;
            if (entryLabels.TryGetValue((entry.Time, entry.Amount), out var forEntry))
            {
                entryLabel = forEntry;
                found++;
            }

            var placed = FromLabel(entryLabel, entry)
                ?? FromRules(entry, completions)
                ?? FromLabel(kindLabels.GetValueOrDefault(EntryKind.Of(entry)), entry)
                ?? new NotPlaced(entry);
            switch (placed)
            {
                case InRun run:
                    inRuns.Add(run);
                    break;
                case RunningCostOf cost:
                    running.Add(cost);
                    break;
                case KeptApart kept:
                    apart.Add(kept);
                    break;
                case NotPlaced waiting:
                    unplaced.Add(waiting);
                    break;
            }
        }

        // A session that is there twice with the same start keeps its first, so that a repeated record never stops
        // the report.
        var sessions = new Dictionary<DateTimeOffset, LedgerSession>();
        foreach (var session in LedgerSessions.Derive(records))
        {
            sessions.TryAdd(session.Start, session);
        }

        return new LedgerRunSet(Group(inRuns, marks, sessions), running, apart, unplaced, unwatched, entryLabels.Count - found);
    }

    /// <summary>The place a label gives, or null for no label or one that places nothing.</summary>
    private static Placement? FromLabel(LedgerRecord? label, LedgerEntry entry)
    {
        switch (label?.Place)
        {
            case LabelPlaces.Run when label.Activity is { } activity && Activities.All.Contains(activity):
                var part = label.Part switch
                {
                    RunParts.Earning => RunParts.Earning,
                    RunParts.Refining when activity == Activities.Mining => RunParts.Refining,
                    RunParts.Cost or RunParts.Refining => RunParts.Cost,
                    _ => null,
                };
                return part is null ? null : (Placement?)new InRun(entry, activity, part, ContractOf(entry));
            case LabelPlaces.Running:
                return RunningCost(entry, label.Cost is RunningCosts.Fuel or RunningCosts.Ammunition or RunningCosts.Repair ? label.Cost : RunningCosts.Unknown);
            case LabelPlaces.Apart:
                return new KeptApart(entry);
            default:
                return null;
        }
    }

    /// <summary>
    /// The rules, which place only what the context shows (docs/ledger.md "The Rules"): a credit just after a
    /// contract's completion, a credit in flight, and a debit while landed in an armistice zone.
    /// </summary>
    /// <param name="completions">The marks that complete a contract, in time order.</param>
    private static Placement? FromRules(LedgerEntry entry, IReadOnlyList<Mark> completions)
    {
        if (entry.IsCredit)
        {
            if (LastAtOrBefore(completions, entry.Time) is { } completed && entry.Time - completed.Time <= RewardWindow)
            {
                return new InRun(entry, Activities.Contract, RunParts.Earning, completed.Key);
            }

            return entry.Context is { IsPilotSeated: true, Landed: false }
                ? (Placement?)new InRun(entry, Activities.Contract, RunParts.Earning, ContractOf(entry))
                : null;
        }

        return entry.Context is { IsPilotSeated: true, Landed: true, Armistice: ZoneStates.Inside } context
            ? (Placement?)RunningCost(entry, string.Equals(context.Mode, Modes.Refuel, StringComparison.OrdinalIgnoreCase) ? RunningCosts.Fuel : RunningCosts.Unknown)
            : null;
    }

    /// <summary>The last mark at <paramref name="time"/> or before, by binary search over marks in time order.</summary>
    private static Mark? LastAtOrBefore(IReadOnlyList<Mark> marks, DateTimeOffset time)
    {
        var low = 0;
        var high = marks.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (marks[middle].Time <= time)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low > 0 ? marks[low - 1] : null;
    }

    /// <summary>A running cost is kept against the ship in its context, or on foot the last ship piloted in the session.</summary>
    private static RunningCostOf RunningCost(LedgerEntry entry, string kind) =>
        new(entry, kind, entry.Context?.Ship ?? entry.PilotedShip);

    private static ContractKey? ContractOf(LedgerEntry entry) =>
        entry.Context?.Contract is { Title: { } title } contract ? ContractKey.Of(null, title, contract.Issuer) : null;

    private static List<Mark> ContractMarks(IReadOnlyList<LedgerRecord> records) =>
        [
            .. records
                .Where(record => record is { Kind: LedgerKinds.Contract, State: not null } && (record.Contract is not null || record.Title is not null))
                .Select(record => new Mark(
                    record.Time,
                    record.State!,
                    ContractKey.Of(record.Contract, record.Title ?? string.Empty, record.Issuer),
                    record.Title,
                    record.Issuer,
                    record.Objectives?.Done,
                    record.Objectives?.Total)),
        ];

    /// <summary>One <c>contract</c> record, with the key that pairs it with the others.</summary>
    private sealed record Mark(DateTimeOffset Time, string State, ContractKey Key, string? Title, string? Issuer, int? Done, int? Total)
    {
        /// <summary>The contract's work is done: completed, or untracked with all its objectives done.</summary>
        public bool IsCompletion =>
            State == ContractStates.Completed || (State == ContractStates.Untracked && Done is { } done && Total is { } total && total > 0 && done >= total);

        public bool IsStart => State is ContractStates.Taken or ContractStates.Tracked;

        public bool IsEnd => State is ContractStates.Failed or ContractStates.Abandoned or ContractStates.Ended;
    }

    /// <summary>A run being made.</summary>
    private sealed class Draft(string activity, ContractKey? contract)
    {
        public string Activity { get; } = activity;

        public ContractKey? Contract { get; } = contract;

        public List<InRun> Entries { get; } = [];

        /// <summary>When a contract ended without a reward.</summary>
        public DateTimeOffset? EndedAt { get; set; }
    }

    private static List<LedgerRun> Group(IReadOnlyList<InRun> placed, IReadOnlyList<Mark> marks, IReadOnlyDictionary<DateTimeOffset, LedgerSession> sessions)
    {
        var drafts = ContractDrafts(placed.Where(entry => entry.Activity == Activities.Contract), marks);
        foreach (var activity in new[] { Activities.Trade, Activities.Mining, Activities.Salvage })
        {
            // A run takes costs, then earnings, and the first cost after an earning opens the next run of its activity.
            Draft? current = null;
            var hasEarning = false;
            foreach (var entry in placed.Where(entry => entry.Activity == activity).OrderBy(entry => entry.Entry.Time))
            {
                var isEarning = entry.Part == RunParts.Earning;
                if (current is null || (!isEarning && hasEarning))
                {
                    current = new Draft(activity, null);
                    drafts.Add(current);
                    hasEarning = false;
                }

                current.Entries.Add(entry);
                hasEarning |= isEarning;
            }
        }

        var ended = drafts.Select(draft => (Draft: draft, WorkEnd: WorkEnd(draft))).ToList();
        var ends = ended
            .Where(item => item.WorkEnd is not null)
            .Select(item => (End: item.WorkEnd!.Value, First: item.Draft.Entries[0].Entry))
            .OrderBy(item => item.End)
            .ToList();
        var marksOf = marks.GroupBy(mark => mark.Key).ToDictionary(group => group.Key, group => group.ToList());
        var runs = new List<LedgerRun>();
        foreach (var (draft, workEnd) in ended.OrderBy(item => item.Draft.Entries[0].Entry.Time))
        {
            var first = draft.Entries[0].Entry;
            var own = draft.Contract is { } key && marksOf.TryGetValue(key, out var found) ? found : [];
            var recorded = own.Where(mark => mark.IsStart && mark.Time <= first.Time).Select(mark => (DateTimeOffset?)mark.Time).LastOrDefault();
            var start = recorded is { } taken ? Min(taken, first.Time) : ImpliedStart(first, ends, sessions);
            var named = own.FirstOrDefault(mark => mark.Title is not null);
            var context = draft.Entries.Select(entry => entry.Entry.Context?.Contract).FirstOrDefault(contract => contract?.Title is not null);
            runs.Add(new LedgerRun(
                draft.Activity,
                draft.Entries,
                start,
                recorded is null,
                workEnd,
                draft.Entries.Any(entry => entry.Part == RunParts.Earning) || draft.EndedAt is not null,
                first.Session,
                draft.Contract,
                named?.Title ?? context?.Title,
                named?.Issuer ?? context?.Issuer));
        }

        return runs;
    }

    /// <summary>
    /// A contract's reward takes the costs of its contract, and those no contract names that came before it in
    /// its session. A contract that ended with no reward takes its own costs. What is left is an open run.
    /// </summary>
    private static List<Draft> ContractDrafts(IEnumerable<InRun> entries, IReadOnlyList<Mark> marks)
    {
        var drafts = new List<Draft>();
        var byContract = new Dictionary<ContractKey, List<InRun>>();
        var bySession = new Dictionary<DateTimeOffset, List<InRun>>();
        foreach (var entry in entries.OrderBy(entry => entry.Entry.Time))
        {
            if (entry.Part != RunParts.Earning)
            {
                var pending = entry.Contract is { } contract
                    ? byContract.TryGetValue(contract, out var own) ? own : byContract[contract] = []
                    : bySession.TryGetValue(entry.Entry.Session ?? default, out var loose) ? loose : bySession[entry.Entry.Session ?? default] = [];
                pending.Add(entry);
                continue;
            }

            var draft = new Draft(Activities.Contract, entry.Contract);
            if (entry.Contract is { } id && byContract.Remove(id, out var costs))
            {
                draft.Entries.AddRange(costs);
            }

            if (bySession.Remove(entry.Entry.Session ?? default, out var looseCosts))
            {
                draft.Entries.AddRange(looseCosts);
            }

            draft.Entries.Sort((a, b) => a.Entry.Time.CompareTo(b.Entry.Time));
            draft.Entries.Add(entry);
            drafts.Add(draft);
        }

        foreach (var end in marks.Where(mark => mark.IsEnd).OrderBy(mark => mark.Time))
        {
            if (!byContract.TryGetValue(end.Key, out var costs))
            {
                continue;
            }

            var own = costs.Where(entry => entry.Entry.Time <= end.Time).ToList();
            if (own.Count == 0)
            {
                continue;
            }

            costs.RemoveAll(entry => entry.Entry.Time <= end.Time);
            var draft = new Draft(Activities.Contract, end.Key) { EndedAt = end.Time };
            draft.Entries.AddRange(own);
            drafts.Add(draft);
        }

        foreach (var (contract, costs) in byContract.Where(pair => pair.Value.Count > 0))
        {
            var draft = new Draft(Activities.Contract, contract);
            draft.Entries.AddRange(costs);
            drafts.Add(draft);
        }

        foreach (var costs in bySession.Values)
        {
            var draft = new Draft(Activities.Contract, null);
            draft.Entries.AddRange(costs);
            drafts.Add(draft);
        }

        return drafts;
    }

    /// <summary>
    /// When a run's work ended: a contract's reward or its failed, abandoned or ended record; a mining run's refinery fee,
    /// or with none its last sale; else the last sale. Null while the run has neither.
    /// </summary>
    private static DateTimeOffset? WorkEnd(Draft draft)
    {
        var earnings = draft.Entries.Where(entry => entry.Part == RunParts.Earning).ToList();
        if (draft.EndedAt is { } ended && earnings.Count == 0)
        {
            return ended;
        }

        if (draft.Activity == Activities.Mining && draft.Entries.LastOrDefault(entry => entry.Part == RunParts.Refining) is { } fee)
        {
            return fee.Entry.Time;
        }

        return earnings.Count == 0 ? null : earnings.Max(entry => entry.Entry.Time);
    }

    /// <summary>
    /// The later of the session's loading screen closing and the end of the work of the run before it in that session,
    /// of any activity. Work done in an earlier session than the run's first entry is not seen.
    /// </summary>
    /// <param name="ends">Each run's end of work with its first entry, by the end, so that the last end before the run is
    /// found by one binary search.</param>
    private static DateTimeOffset ImpliedStart(
        LedgerEntry first,
        List<(DateTimeOffset End, LedgerEntry First)> ends,
        IReadOnlyDictionary<DateTimeOffset, LedgerSession> sessions)
    {
        if (first.Session is not { } sessionStart)
        {
            return first.Time;
        }

        var start = sessions.TryGetValue(sessionStart, out var session) && session.InGame is { } inGame ? inGame : sessionStart;

        // The latest end at the first entry or before, of a run other than this one.
        var low = 0;
        var high = ends.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (ends[middle].End <= first.Time)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        var before = low - 1;
        while (before >= 0 && ReferenceEquals(ends[before].First, first))
        {
            before--;
        }

        if (before >= 0 && ends[before].End >= sessionStart && ends[before].End > start)
        {
            start = ends[before].End;
        }

        return Min(start, first.Time);
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a <= b ? a : b;
}
