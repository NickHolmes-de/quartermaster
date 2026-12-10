namespace Mags.Ledger;

/// <summary>
/// Groups the ledger's entries into runs by the rules of docs/ledger-runs.md "The Runs". It is derived at each load from
/// the raw records and the labels, so that a changed rule or a new label recomputes the whole history (DATA-10).
/// </summary>
public static class LedgerRuns
{
    /// <summary>A reward within this long after a contract's completion is that contract's.</summary>
    public static readonly TimeSpan RewardWindow = TimeSpan.FromSeconds(10);

    /// <param name="factions">The universe's stores' factions of contracts, which name a contract run's faction first (docs/ledger-runs.md "A Contract's Faction"); none by default.</param>
    public static LedgerRunSet Derive(IReadOnlyList<LedgerRecord> records, ContractFactions? factions = null)
    {
        var entries = LedgerEntries.Derive(records);

        // A session that is there twice with the same start keeps its first, so that a repeated record never stops
        // the report.
        var sessions = new Dictionary<DateTimeOffset, LedgerSession>();
        foreach (var session in LedgerSessions.Derive(records))
        {
            sessions.TryAdd(session.Start, session);
        }

        var claims = LedgerLosses.Fees(records, entries);
        var claimDebits = new Dictionary<LedgerEntry, string?>(ReferenceEqualityComparer.Instance);
        foreach (var claim in claims.Where(claim => claim.Debit is not null))
        {
            claimDebits[claim.Debit!] = claim.Loss?.ShipClass;
        }

        var (marks, endedUnwatched) = ContractMarks(records, entries, sessions);
        var completions = marks.Where(mark => mark.IsCompletion).OrderBy(mark => mark.Time).ToList();
        var rewarded = new HashSet<Mark>(ReferenceEqualityComparer.Instance);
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
                ?? FromRules(entry, completions, rewarded, claimDebits)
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

        return new LedgerRunSet(Group(inRuns, marks, rewarded, sessions, factions ?? ContractFactions.None), running, apart, unplaced, unwatched, entryLabels.Count - found, endedUnwatched, claims, entries);
    }

    /// <summary>The place a label gives, or null for no label or one that places nothing.</summary>
    private static Placement? FromLabel(LedgerRecord? label, LedgerEntry entry)
    {
        switch (label?.Place)
        {
            case LabelPlaces.Run when RunActivity.FromName(label.Activity) is { } activity:
                // The label's text is read here, where the JSON becomes a type; a part it doesn't name places nothing.
                var part = label.Part switch
                {
                    RunParts.Earning => RunPart.Earning,
                    RunParts.Refining when activity == RunActivity.Mining => RunPart.Refining,
                    RunParts.Cost or RunParts.Refining => RunPart.Cost,
                    _ => null,
                };
                return part is null ? null : (Placement?)new InRun(entry, activity, part, ContractOf(entry));
            case LabelPlaces.Running:
                return RunningCost(entry, RunningCostKind.FromName(label.Cost));
            case LabelPlaces.Apart:
                return new KeptApart(entry);
            default:
                return null;
        }
    }

    /// <summary>
    /// The rules, which place only what the context shows (docs/ledger-runs.md "The Rules"): a credit just after a
    /// contract's completion, a credit in flight, a claim's debit, and a debit while landed in an armistice zone. A credit after
    /// completions goes to the one it follows most closely that has no reward yet, so that two contracts ending together
    /// take one credit each (docs/ledger-runs.md "The Rules"). Once every completion it follows has its
    /// reward, it goes to the closest, so that a reward paid in two credits stays with its contract.
    /// </summary>
    /// <param name="completions">The marks that complete a contract, in time order.</param>
    /// <param name="rewarded">The completions that have their reward, which this adds to.</param>
    /// <param name="claimDebits">The debits claims took, each with the class of the ship its claim is for, or null for no ship.</param>
    private static Placement? FromRules(LedgerEntry entry, IReadOnlyList<Mark> completions, HashSet<Mark> rewarded, Dictionary<LedgerEntry, string?> claimDebits)
    {
        if (claimDebits.TryGetValue(entry, out var claimed))
        {
            return new RunningCostOf(entry, RunningCostKind.Claim, claimed);
        }

        if (entry.IsCredit)
        {
            var last = LastAtOrBefore(completions, entry.Time);
            for (var index = last; index >= 0 && entry.Time - completions[index].Time <= RewardWindow; index--)
            {
                var completed = completions[index];
                if (!rewarded.Contains(completed))
                {
                    Rewarded(index, completions, rewarded);
                    return new InRun(entry, RunActivity.Contract, RunPart.Earning, completed.Key);
                }
            }

            if (last >= 0 && entry.Time - completions[last].Time <= RewardWindow)
            {
                return new InRun(entry, RunActivity.Contract, RunPart.Earning, completions[last].Key);
            }

            return entry.Context is { IsPilotSeated: true, Landed: false }
                ? (Placement?)new InRun(entry, RunActivity.Contract, RunPart.Earning, ContractOf(entry))
                : null;
        }

        return entry.Context is { IsPilotSeated: true, Landed: true, Armistice: ZoneStates.Inside } context
            ? (Placement?)RunningCost(entry, string.Equals(context.Mode, Modes.Refuel, StringComparison.OrdinalIgnoreCase) ? RunningCostKind.Fuel : RunningCostKind.Unknown)
            : null;
    }

    /// <summary>
    /// Marks a completion as rewarded, with every other completion of its contract within the reward window of it, so
    /// that a contract the sources complete twice, as <c>completed</c> and <c>untracked</c> on 5.0, takes one credit.
    /// </summary>
    private static void Rewarded(int index, IReadOnlyList<Mark> completions, HashSet<Mark> rewarded)
    {
        var completed = completions[index];
        rewarded.Add(completed);
        for (var other = index - 1; other >= 0 && completed.Time - completions[other].Time <= RewardWindow; other--)
        {
            if (completions[other].Key == completed.Key)
            {
                rewarded.Add(completions[other]);
            }
        }

        for (var other = index + 1; other < completions.Count && completions[other].Time - completed.Time <= RewardWindow; other++)
        {
            if (completions[other].Key == completed.Key)
            {
                rewarded.Add(completions[other]);
            }
        }
    }

    /// <summary>The index of the last mark at <paramref name="time"/> or before, by binary search over marks in time order; -1 for none.</summary>
    private static int LastAtOrBefore(IReadOnlyList<Mark> marks, DateTimeOffset time)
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

        return low - 1;
    }

    /// <summary>A running cost is kept against the ship in its context, or on foot the last ship piloted in the session.</summary>
    private static RunningCostOf RunningCost(LedgerEntry entry, RunningCostKind kind) =>
        new(entry, kind, entry.Context?.Ship ?? entry.PilotedShip);

    private static ContractKey? ContractOf(LedgerEntry entry) =>
        entry.Context?.Contract is { Title: { } title } contract ? ContractKey.Of(null, title, contract.Issuer) : null;

    /// <summary>
    /// The <c>contract</c> records as marks, in time order. Only a contract's first <c>taken</c> is kept, so that the
    /// game's announcing it again is no new taking. An end in a gap of its session, while the app was not watching, is
    /// left out, so that the contract is in no run, and counted when an unwatched entry spans it (docs/ledger-runs.md "A Contract").
    /// </summary>
    private static (List<Mark> Marks, int EndedUnwatched) ContractMarks(
        IReadOnlyList<LedgerRecord> records,
        IReadOnlyList<LedgerEntry> entries,
        Dictionary<DateTimeOffset, LedgerSession> sessions)
    {
        var spans = entries.Where(entry => !entry.IsWatched).Select(entry => (entry.From, To: entry.Time)).ToList();
        var taken = new HashSet<ContractKey>();
        var marks = new List<Mark>();
        var endedUnwatched = 0;
        foreach (var record in records
            .Where(record => record is { Kind: LedgerKinds.Contract, State: not null } && (record.Contract is not null || record.Title is not null))
            .OrderBy(record => record.Time))
        {
            var mark = new Mark(
                record.Time,
                record.State!,
                ContractKey.Of(record.Contract, record.Title ?? string.Empty, record.Issuer),
                record.Title,
                record.Issuer,
                record.Objectives?.Done,
                record.Objectives?.Total,
                record.Session,
                record.Definition,
                record.DefinitionId,
                record.Game);
            if (mark.State == ContractStates.Taken && !taken.Add(mark.Key))
            {
                continue;
            }

            if ((mark.IsCompletion || mark.IsEnd)
                && mark.Session is { } start
                && sessions.TryGetValue(start, out var session)
                && session.Gaps.Any(gap => gap.From <= mark.Time && mark.Time <= gap.To))
            {
                endedUnwatched += spans.Exists(span => span.From < mark.Time && mark.Time <= span.To) ? 1 : 0;
                continue;
            }

            marks.Add(mark);
        }

        return (marks, endedUnwatched);
    }

    /// <summary>One <c>contract</c> record, with the key that pairs it with the others.</summary>
    private sealed record Mark(
        DateTimeOffset Time,
        string State,
        ContractKey Key,
        string? Title,
        string? Issuer,
        int? Done,
        int? Total,
        DateTimeOffset? Session,
        string? Definition,
        string? DefinitionId,
        string? Game)
    {
        /// <summary>The contract's work is done: completed, or untracked with all its objectives done.</summary>
        public bool IsCompletion =>
            State == ContractStates.Completed || (State == ContractStates.Untracked && Done is { } done && Total is { } total && total > 0 && done >= total);

        public bool IsStart => State is ContractStates.Taken or ContractStates.Tracked;

        public bool IsEnd => State is ContractStates.Failed or ContractStates.Abandoned or ContractStates.Ended;
    }

    /// <summary>A run being made.</summary>
    private sealed class Draft(RunActivity activity, ContractKey? contract)
    {
        public RunActivity Activity { get; } = activity;

        public ContractKey? Contract { get; } = contract;

        public List<InRun> Entries { get; } = [];

        /// <summary>When a contract ended without a reward.</summary>
        public DateTimeOffset? EndedAt { get; set; }

        /// <summary>The session of that end.</summary>
        public DateTimeOffset? EndedSession { get; set; }
    }

    private static List<LedgerRun> Group(
        IReadOnlyList<InRun> placed,
        IReadOnlyList<Mark> marks,
        HashSet<Mark> rewarded,
        IReadOnlyDictionary<DateTimeOffset, LedgerSession> sessions,
        ContractFactions factions)
    {
        var drafts = ContractDrafts(placed.Where(entry => entry.Activity == RunActivity.Contract), marks, rewarded);
        foreach (var activity in new[] { RunActivity.Trade, RunActivity.Mining, RunActivity.Salvage })
        {
            // A run takes costs, then earnings, and the first cost after an earning opens the next run of its activity.
            Draft? current = null;
            var hasEarning = false;
            foreach (var entry in placed.Where(entry => entry.Activity == activity).OrderBy(entry => entry.Entry.Time))
            {
                var isEarning = entry.Part == RunPart.Earning;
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
            var (start, implied) =
                own.FirstOrDefault(mark => mark.State == ContractStates.Taken) is { } taken ? StartFrom(taken.Time, draft, workEnd, ends, sessions)
                : own.LastOrDefault(mark => mark.IsStart && mark.Time <= first.Time) is { } tracked ? (Min(tracked.Time, first.Time), false)
                : (ImpliedStart(first.Session, first.Time, first, ends, sessions), true);
            var named = own.FirstOrDefault(mark => mark.Title is not null);
            var definition = own.Select(mark => mark.Definition).FirstOrDefault(definition => definition is not null);
            var definitionId = own.Select(mark => mark.DefinitionId).FirstOrDefault(id => id is not null);
            var context = draft.Entries.Select(entry => entry.Entry.Context?.Contract).FirstOrDefault(contract => contract?.Title is not null);
            runs.Add(new LedgerRun(
                draft.Activity,
                draft.Entries,
                start,
                implied,
                workEnd,
                draft.Entries.Any(entry => entry.Part == RunPart.Earning) || draft.EndedAt is not null,
                first.Session,
                draft.Contract,
                named?.Title ?? context?.Title,
                own.Select(mark => mark.Issuer).FirstOrDefault(issuer => issuer is not null) ?? context?.Issuer,
                definition,
                definitionId,
                factions.Of(ChannelOf(own.Select(mark => mark.Game).FirstOrDefault(game => game is not null)), definitionId, definition)));
        }

        return runs;
    }

    /// <summary>
    /// A contract run's start from its first <c>taken</c> record (the log): the later of the taking and its implied start in the session of
    /// its end, so that a contract held across sessions, or idle during other work, doesn't take their hours (docs/ledger-runs.md
    /// "How a Run Is Made"). It is implied when the implied start is the later.
    /// </summary>
    private static (DateTimeOffset Start, bool Implied) StartFrom(
        DateTimeOffset taken,
        Draft draft,
        DateTimeOffset? workEnd,
        List<(DateTimeOffset End, LedgerEntry First)> ends,
        IReadOnlyDictionary<DateTimeOffset, LedgerSession> sessions)
    {
        var first = draft.Entries[0].Entry;
        var endSession = draft.EndedAt is not null && draft.Entries.All(entry => entry.Part != RunPart.Earning)
            ? draft.EndedSession
            : draft.Entries[^1].Entry.Session;

        // The run's first entry in the session of its end, or with none there, the end itself.
        if (endSession is null)
        {
            return (Min(taken, first.Time), false);
        }

        var inSession = draft.Entries.FirstOrDefault(entry => entry.Entry.Session == endSession)?.Entry.Time;
        var anchor = inSession ?? workEnd ?? first.Time;

        // With no entry in that session the time is the run's own end, and an end at that same moment is not before it.
        var implied = ImpliedStart(endSession, anchor, first, ends, sessions, strictlyBefore: inSession is null);
        return implied > taken ? (implied, true) : (Min(taken, anchor), false);
    }

    /// <summary>
    /// A contract's reward takes the costs of its contract, and those no contract names that came before it in
    /// its session. A contract that ended with no reward, or completed with none, takes its own costs. What is left is an
    /// open run.
    /// </summary>
    /// <param name="rewarded">The completions that took a reward: any other completion ends its contract as a failure does.</param>
    private static List<Draft> ContractDrafts(IEnumerable<InRun> entries, IReadOnlyList<Mark> marks, HashSet<Mark> rewarded)
    {
        var drafts = new List<Draft>();
        var byContract = new Dictionary<ContractKey, List<InRun>>();
        var bySession = new Dictionary<DateTimeOffset, List<InRun>>();
        var rewards = new Dictionary<ContractKey, Draft>();
        foreach (var entry in entries.OrderBy(entry => entry.Entry.Time))
        {
            if (entry.Part != RunPart.Earning)
            {
                var pending = entry.Contract is { } contract
                    ? byContract.TryGetValue(contract, out var own) ? own : byContract[contract] = []
                    : bySession.TryGetValue(entry.Entry.Session ?? default, out var loose) ? loose : bySession[entry.Entry.Session ?? default] = [];
                pending.Add(entry);
                continue;
            }

            // A second credit of a contract's reward, within the window of its first, joins its run.
            if (entry.Contract is { } paid
                && rewards.TryGetValue(paid, out var earlier)
                && entry.Entry.Time - earlier.Entries[^1].Entry.Time <= RewardWindow)
            {
                earlier.Entries.Add(entry);
                continue;
            }

            var draft = new Draft(RunActivity.Contract, entry.Contract);
            if (entry.Contract is { } reward)
            {
                rewards[reward] = draft;
            }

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

        foreach (var end in marks.Where(mark => mark.IsEnd || (mark.IsCompletion && !rewarded.Contains(mark))).OrderBy(mark => mark.Time))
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
            var draft = new Draft(RunActivity.Contract, end.Key) { EndedAt = end.Time, EndedSession = end.Session };
            draft.Entries.AddRange(own);
            drafts.Add(draft);
        }

        foreach (var (contract, costs) in byContract.Where(pair => pair.Value.Count > 0))
        {
            var draft = new Draft(RunActivity.Contract, contract);
            draft.Entries.AddRange(costs);
            drafts.Add(draft);
        }

        foreach (var costs in bySession.Values)
        {
            var draft = new Draft(RunActivity.Contract, null);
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
        var earnings = draft.Entries.Where(entry => entry.Part == RunPart.Earning).ToList();
        if (draft.EndedAt is { } ended && earnings.Count == 0)
        {
            return ended;
        }

        if (draft.Activity == RunActivity.Mining && draft.Entries.LastOrDefault(entry => entry.Part == RunPart.Refining) is { } fee)
        {
            return fee.Entry.Time;
        }

        return earnings.Count == 0 ? null : earnings.Max(entry => entry.Entry.Time);
    }

    /// <summary>
    /// The later of the session's loading screen closing and the end of the work of the run before it in that session,
    /// of any activity, for a run whose work in <paramref name="session"/> begins at <paramref name="time"/>. Work done in
    /// an earlier session is not seen.
    /// </summary>
    /// <param name="first">The run's first entry, by which its own end is told from the others'.</param>
    /// <param name="strictlyBefore">Whether only an end before <paramref name="time"/> counts, for a time that is the run's own end.</param>
    /// <param name="ends">Each run's end of work with its first entry, by the end, so that the last end before the run is
    /// found by one binary search.</param>
    private static DateTimeOffset ImpliedStart(
        DateTimeOffset? session,
        DateTimeOffset time,
        LedgerEntry first,
        List<(DateTimeOffset End, LedgerEntry First)> ends,
        IReadOnlyDictionary<DateTimeOffset, LedgerSession> sessions,
        bool strictlyBefore = false)
    {
        if (session is not { } sessionStart)
        {
            return time;
        }

        var start = sessions.TryGetValue(sessionStart, out var found) && found.InGame is { } inGame ? inGame : sessionStart;

        // The latest end at that time or before, of a run other than this one.
        var low = 0;
        var high = ends.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (strictlyBefore ? ends[middle].End < time : ends[middle].End <= time)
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

        return Min(start, time);
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a <= b ? a : b;

    /// <summary>
    /// The channel a record's <c>game</c> names: its first word, as in <c>LIVE 4.10.0.1</c>; null for none, or for a
    /// game named by its build alone (DATA-12).
    /// </summary>
    internal static string? ChannelOf(string? game)
    {
        if (game is null)
        {
            return null;
        }

        var cut = game.IndexOf(' ', StringComparison.Ordinal);
        var channel = cut < 0 ? game : game[..cut];
        return channel.Length == 0 || channel == "build" ? null : channel;
    }
}
