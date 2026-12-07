using Quartermaster.Calendar;

namespace Quartermaster.Ledger;

/// <summary>
/// Works out what each loss of a ship cost (docs/ledger-measures.md "What a Loss Cost"): the claim's fee and the
/// contracts that failed with it, from the same derivation as the runs, at each load (DATA-10).
/// </summary>
public static class LedgerLosses
{
    /// <summary>A contract whose <c>failed</c> record comes this long after a loss, or less, failed with it.</summary>
    public static readonly TimeSpan FailedWithin = TimeSpan.FromSeconds(60);

    /// <summary>The fewest paid runs of a definition from which what it usually pays is said.</summary>
    public const int LeastForUsual = 3;

    /// <summary>
    /// Each <c>claim</c> record in a session, in time order, with the loss it is for: the last <c>ship.lost</c> record
    /// before it, or at its time, in the same session that no earlier claim took; none with no such loss
    /// (docs/ledger-runs.md "The Claim's Debit"). A claim with no session is for no loss.
    /// </summary>
    public static IReadOnlyList<(LedgerRecord Claim, LedgerRecord? Loss)> Claims(IReadOnlyList<LedgerRecord> records)
    {
        var unclaimed = new Dictionary<DateTimeOffset, List<LedgerRecord>>();
        var pairs = new List<(LedgerRecord Claim, LedgerRecord? Loss)>();
        foreach (var record in records
            .Where(record => record.Kind is LedgerKinds.ShipLost or LedgerKinds.Claim)
            .OrderBy(record => record.Time)
            .ThenBy(record => record.Kind == LedgerKinds.Claim ? 1 : 0))
        {
            if (record.Session is not { } session)
            {
                if (record.Kind == LedgerKinds.Claim)
                {
                    pairs.Add((record, null));
                }

                continue;
            }

            if (!unclaimed.TryGetValue(session, out var losses))
            {
                unclaimed[session] = losses = [];
            }

            if (record.Kind == LedgerKinds.ShipLost)
            {
                losses.Add(record);
                continue;
            }

            LedgerRecord? loss = null;
            if (losses.Count > 0)
            {
                loss = losses[^1];
                losses.RemoveAt(losses.Count - 1);
            }

            pairs.Add((record, loss));
        }

        return pairs;
    }

    /// <summary>
    /// Each claim with its loss and its debit: the claims of <see cref="Claims"/>, each with the debit
    /// <see cref="LedgerPurchases.ClaimDebits(IReadOnlyList{LedgerRecord}, IReadOnlyList{LedgerEntry})"/> gives it.
    /// </summary>
    internal static List<ClaimFee> Fees(IReadOnlyList<LedgerRecord> records, IReadOnlyList<LedgerEntry> entries)
    {
        var debits = new Dictionary<LedgerRecord, LedgerEntry>(ReferenceEqualityComparer.Instance);
        foreach (var (claim, debit) in LedgerPurchases.ClaimDebits(records, entries))
        {
            debits[claim] = debit;
        }

        return [.. Claims(records).Select(pair => new ClaimFee(pair.Claim, pair.Loss, debits.GetValueOrDefault(pair.Claim)))];
    }

    /// <summary>
    /// Each loss in a session, in time order, with what it cost, and the figures by ship for all time and each calendar
    /// month in the PC's local time, a loss in the month of its time.
    /// </summary>
    /// <param name="records">The ledger's records, in time order, as the load gives them.</param>
    /// <param name="set">The runs and the claims' fees the records give.</param>
    /// <param name="local">Says which month a loss falls in.</param>
    /// <param name="factions">The universe's stores' factions of contracts, which name a failed contract's faction first.</param>
    internal static (List<LossFigure> Losses, List<LossPeriod> Periods) Work(
        IReadOnlyList<LedgerRecord> records,
        LedgerRunSet set,
        TimeZoneInfo local,
        ContractFactions factions)
    {
        var losses = records
            .Where(record => record is { Kind: LedgerKinds.ShipLost, Session: not null })
            .OrderBy(record => record.Time)
            .ToList();
        if (losses.Count == 0)
        {
            return ([], [new LossPeriod(LedgerMeasures.AllTime, [])]);
        }

        // A claim's debit is its loss's fee only where it was placed as a claim, so that a debit a label for that entry
        // placed elsewhere is not counted here and not as a running cost.
        var placed = set.RunningCosts.Where(cost => cost.Kind == RunningCostKind.Claim).Select(cost => cost.Entry).ToHashSet(ReferenceEqualityComparer.Instance);
        var fees = new Dictionary<LedgerRecord, long>(ReferenceEqualityComparer.Instance);
        foreach (var claim in set.Claims.Where(claim => claim is { Loss: not null, Debit: not null } && placed.Contains(claim.Debit)))
        {
            fees[claim.Loss!] = -claim.Debit!.Amount;
        }

        var failed = FailedWith(records, losses, Usual(set.Runs), factions);
        var stopAt = LedgerLegs.StopAt(records);

        var figures = new List<LossFigure>();
        for (var index = 0; index < losses.Count; index++)
        {
            var loss = losses[index];
            var fee = fees.TryGetValue(loss, out var paid) ? (long?)paid : null;
            var contracts = failed[index];
            figures.Add(new LossFigure(
                loss.Time,
                loss.Session,
                loss.ShipClass ?? LedgerMeasures.NoShip,
                loss.Reason,
                stopAt(loss.Time),
                [.. set.Runs.Where(run => run.Start <= loss.Time && (run.WorkEnd is { } end ? loss.Time <= end : run.Session == loss.Session))],
                fee,
                contracts,
                (fee ?? 0) + contracts.Sum(contract => contract.UsualEarning ?? 0),
                fee is not null && contracts.TrueForAll(contract => contract.UsualEarning is not null)));
        }

        var periods = new List<LossPeriod> { Period(LedgerMeasures.AllTime, figures) };
        foreach (var month in figures.GroupBy(figure => LedgerMeasures.MonthKey(LocalCalendar.LocalDate(figure.Time, local))).OrderBy(group => group.Key))
        {
            periods.Add(Period(LedgerMeasures.MonthName(month.Key), [.. month]));
        }

        return (figures, periods);
    }

    /// <summary>
    /// For each loss, by index, the contracts that failed with it: those whose first <c>failed</c> record came within
    /// <see cref="FailedWithin"/> after it, whichever ship or run they were. A failure within the window of two losses
    /// goes to the later, the closer, so that it counts once.
    /// </summary>
    private static List<FailedContract>[] FailedWith(
        IReadOnlyList<LedgerRecord> records,
        List<LedgerRecord> losses,
        Dictionary<string, long> usual,
        ContractFactions factions)
    {
        var result = new List<FailedContract>[losses.Count];
        for (var index = 0; index < losses.Count; index++)
        {
            result[index] = [];
        }

        var contracts = records
            .Where(record => record.Kind == LedgerKinds.Contract && (record.Contract is not null || record.Title is not null))
            .OrderBy(record => record.Time)
            .ToLookup(record => ContractKey.Of(record.Contract, record.Title ?? string.Empty, record.Issuer));
        var seen = new HashSet<ContractKey>();
        var last = -1;
        foreach (var record in contracts.SelectMany(own => own).Where(record => record.State == ContractStates.Failed).OrderBy(record => record.Time))
        {
            var key = ContractKey.Of(record.Contract, record.Title ?? string.Empty, record.Issuer);
            if (!seen.Add(key))
            {
                continue;
            }

            while (last + 1 < losses.Count && losses[last + 1].Time <= record.Time)
            {
                last++;
            }

            if (last < 0 || record.Time - losses[last].Time > FailedWithin)
            {
                continue;
            }

            // The first of each its records hold, as a contract run takes them, since a record written before the
            // objective marker has no definition.
            var own = contracts[key];
            var definition = own.Select(mark => mark.Definition).FirstOrDefault(value => value is not null);
            var definitionId = own.Select(mark => mark.DefinitionId).FirstOrDefault(value => value is not null);
            var game = own.Select(mark => mark.Game).FirstOrDefault(value => value is not null);
            var issuer = own.Select(mark => mark.Issuer).FirstOrDefault(value => value is not null);
            result[last].Add(new FailedContract(
                record.Time,
                definition,
                factions.Of(LedgerRuns.ChannelOf(game), definitionId, definition) ?? issuer ?? ContractDefinition.Giver(definition),
                ContractDefinition.Difficulty(definition),
                definition is not null && usual.TryGetValue(definition, out var earning) ? earning : null));
        }

        return result;
    }

    /// <summary>
    /// What each definition usually pays: the median earning of its closed contract runs that were paid, rounded half
    /// away from zero to whole aUEC, for a definition with <see cref="LeastForUsual"/> such runs or more.
    /// </summary>
    private static Dictionary<string, long> Usual(IReadOnlyList<LedgerRun> runs) =>
        runs
            .Where(run => run.Activity == RunActivity.Contract && run is { IsClosed: true, Definition: not null } && run.Earnings > 0)
            .GroupBy(run => run.Definition!, StringComparer.Ordinal)
            .Where(group => group.Count() >= LeastForUsual)
            .ToDictionary(
                group => group.Key,
                group => (long)Math.Round(LedgerMeasures.Quantile([.. group.Select(run => (double)run.Earnings).Order()], 0.5), MidpointRounding.AwayFromZero),
                StringComparer.Ordinal);

    private static LossPeriod Period(string period, IReadOnlyList<LossFigure> figures) => new(
        period,
        [
            .. figures
                .GroupBy(figure => figure.Ship, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new ShipLosses(
                    group.Key,
                    group.Count(),
                    group.Count(figure => figure.ClaimFee is not null),
                    group.Sum(figure => figure.ClaimFee ?? 0),
                    group.Sum(figure => figure.Failed.Count),
                    group.Sum(figure => figure.Cost),
                    group.All(figure => figure.IsWhole))),
        ]);
}
