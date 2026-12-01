using System.Text.Json;
using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// The ledger's queries as the LLM's tools, against made-up records. Every field the allow-list does not name carries
/// a marker value, and no result may hold one (DATA-17).
/// </summary>
public sealed class LedgerQueriesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly LedgerContext InFlight = new() { Seat = "SEATED", Role = "PILOT", Ship = "DRAK_Cutlass_Black", Landed = false, Armistice = "MARKERZONE" };

    private static readonly List<LedgerRecord> Records =
    [
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0, Channel = "MARKERCHANNEL", Build = "MARKERBUILD" },
        new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
        new() { Kind = LedgerKinds.Contract, Time = T0, State = ContractStates.Tracked, Title = "MARKERTITLE", Issuer = "Crusader\u202E Security", Contract = "MARKERID", Session = T0 },
        Balance(T0, 1_000),
        Balance(T0.AddMinutes(36), 13_437),
        new() { Kind = LedgerKinds.Contract, Time = T0.AddMinutes(36), State = "completed", Title = "MARKERTITLE", Issuer = "Crusader\u202E Security", Contract = "MARKERID", Session = T0 },
    ];

    private TripNow _trip = new(null, false, null, null, null, null);

    private readonly LedgerQueries _queries;

    public LedgerQueriesTests() =>
        _queries = new(_ => Task.FromResult<IReadOnlyList<LedgerRecord>>(Records), TimeZoneInfo.Utc, new FixedTime(T0.AddDays(3)), () => _trip);

    [Fact]
    public async Task Earnings_ThisMonthByFaction_GivesTheFiguresRoundedAndTheNameCleaned()
    {
        var result = await _queries.EarningsAsync(new LedgerPeriod(LedgerPeriod.ThisMonth), EarningsBy.Faction, TestContext.Current.CancellationToken);

        Assert.Equal("this_month (2026-11)", result.Period);
        var group = Assert.Single(result.Groups);
        Assert.Equal(("Crusader Security", "1", "12,400", "0.6"), (group.Faction, group.Runs, group.Profit, group.Hours));
        Assert.Equal(["20,700"], group.RunRates);
        Assert.Equal(("1", "12,400", "20,700"), (result.TotalRuns, result.TotalProfit, result.TotalRate));
        Assert.Equal("1", result.Count);
        NoMarker(LlmAllowList.Bounded(result));
    }

    [Fact]
    public async Task Earnings_AMonthWithNoRun_SaysSo()
    {
        var result = await _queries.EarningsAsync(new LedgerPeriod(LedgerPeriod.LastMonth), EarningsBy.Ship, TestContext.Current.CancellationToken);

        Assert.Equal("last_month (2026-10)", result.Period);
        Assert.Empty(result.Groups);
        Assert.Equal(LedgerQueries.NoRunNote, result.Note);
    }

    [Fact]
    public async Task Earnings_ByShip_SpeaksTheShipsClassAsAName()
    {
        var result = await _queries.EarningsAsync(new LedgerPeriod(LedgerPeriod.All), EarningsBy.Ship, TestContext.Current.CancellationToken);

        Assert.Equal("Cutlass Black", Assert.Single(result.Groups).Ship);
    }

    [Fact]
    public async Task Earnings_ByShip_GivesTheCostsOutsideRunsAndTheProfitAfterThem()
    {
        var withoutCosts = Assert.Single((await _queries.EarningsAsync(new LedgerPeriod(LedgerPeriod.ThisMonth), EarningsBy.Ship, TestContext.Current.CancellationToken)).Groups);
        List<LedgerRecord> records = [.. Records, Balance(T0.AddMinutes(50), 12_937) with { At = InFlight with { Landed = true, Armistice = "inside" } }];
        var queries = new LedgerQueries(_ => Task.FromResult<IReadOnlyList<LedgerRecord>>(records), TimeZoneInfo.Utc, new FixedTime(T0.AddDays(3)), () => _trip);

        var withCosts = Assert.Single((await queries.EarningsAsync(new LedgerPeriod(LedgerPeriod.ThisMonth), EarningsBy.Ship, TestContext.Current.CancellationToken)).Groups);
        var byActivity = Assert.Single((await queries.EarningsAsync(new LedgerPeriod(LedgerPeriod.ThisMonth), EarningsBy.Activity, TestContext.Current.CancellationToken)).Groups);
        var byFaction = Assert.Single((await queries.EarningsAsync(new LedgerPeriod(LedgerPeriod.ThisMonth), EarningsBy.Faction, TestContext.Current.CancellationToken)).Groups);

        Assert.Equal(("Cutlass Black", "12,400", "0", "12,400"), (withoutCosts.Ship, withoutCosts.Profit, withoutCosts.RunningCostsOutsideRuns, withoutCosts.ProfitAfterRunningCosts));
        Assert.Equal(("Cutlass Black", "12,400", "500", "11,900"), (withCosts.Ship, withCosts.Profit, withCosts.RunningCostsOutsideRuns, withCosts.ProfitAfterRunningCosts));
        Assert.All([byActivity, byFaction], g => Assert.Equal(((string?)null, (string?)null), (g.RunningCostsOutsideRuns, g.ProfitAfterRunningCosts)));
        Assert.DoesNotContain("outside_runs", LlmAllowList.Bounded(await queries.EarningsAsync(new LedgerPeriod(LedgerPeriod.ThisMonth), EarningsBy.Activity, TestContext.Current.CancellationToken)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RecentRuns_GivesTheRunWithItsLocalDate()
    {
        var result = await _queries.RecentRunsAsync(5, null, TestContext.Current.CancellationToken);

        var run = Assert.Single(result.Runs);
        Assert.Equal(("contract", "Cutlass Black", "Crusader Security", "2026-11-02", "12,400", "0.6", "20,700", "0"), (run.Activity, run.Ship, run.Faction, run.Date, run.Profit, run.Hours, run.Rate, run.RunningCosts));
        NoMarker(LlmAllowList.Bounded(result));
        Assert.Empty((await _queries.RecentRunsAsync(5, "mining", TestContext.Current.CancellationToken)).Runs);
    }

    [Fact]
    public async Task RunningCostsAndStatus_HoldNoMarker()
    {
        var costs = await _queries.RunningCostsAsync(new LedgerPeriod(LedgerPeriod.All), TestContext.Current.CancellationToken);
        var status = await _queries.StatusAsync(TestContext.Current.CancellationToken);

        NoMarker(LlmAllowList.Bounded(costs));
        NoMarker(LlmAllowList.Bounded(status));
        Assert.Equal("0", status.WaitingForLabel);
        Assert.Equal("0", status.OpenRunsCount);
        Assert.Equal("1", (await _queries.RecentRunsAsync(5, null, TestContext.Current.CancellationToken)).Count);
    }

    [Fact]
    public async Task CostsByStop_GroupsThePaymentsByThePlace_NamesItThroughTheStore_AndCountsTheUnknown()
    {
        var landed = InFlight with { Landed = true, Armistice = "inside", Destination = null };
        LedgerContext Arrived(string to) => InFlight with { Destination = to };
        List<LedgerRecord> records =
        [
            new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0, Channel = "MARKERCHANNEL" },
            new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
            new() { Kind = LedgerKinds.Quantum, Time = T0.AddMinutes(1), State = QuantumStates.Arrived, At = Arrived("OOC_Port_A"), Session = T0 },
            Balance(T0.AddMinutes(2), 10_000) with { At = landed },
            Balance(T0.AddMinutes(5), 9_000) with { At = landed },
            Balance(T0.AddMinutes(8), 7_000) with { At = landed },
            new() { Kind = LedgerKinds.Quantum, Time = T0.AddMinutes(20), State = QuantumStates.Arrived, At = Arrived("OOC_Port_B"), Session = T0 },
            Balance(T0.AddMinutes(22), 6_500) with { At = landed },
            new() { Kind = LedgerKinds.Quantum, Time = T0.AddMinutes(40), State = QuantumStates.Arrived, At = Arrived("MARKER_beacon"), Session = T0 },
            Balance(T0.AddMinutes(42), 6_000) with { At = landed },
            Repair(T0.AddMinutes(8), -2_000),
            Repair(T0.AddMinutes(42), -500),
        ];
        var store = new Quartermaster.Places.PlaceIndex(new Quartermaster.Places.PlaceStore(Quartermaster.Places.PlaceStore.CurrentFormat, "LIVE", "made-up", "0.0", "0", T0,
        [
            new("MARKERKEY_Port", "Made-Up Port", Quartermaster.Places.PlaceKind.Station, null, true, null, [], ["OOC_Port_A", "OOC_Port_B"]),
        ]));
        var queries = new LedgerQueries(_ => Task.FromResult<IReadOnlyList<LedgerRecord>>(records), TimeZoneInfo.Utc, new FixedTime(T0.AddDays(3)), () => _trip, StopNames.Through(() => store), () => store);

        var any = await queries.CostsByStopAsync(new LedgerPeriod(LedgerPeriod.All), "any", null, TestContext.Current.CancellationToken);
        var repair = await queries.CostsByStopAsync(new LedgerPeriod(LedgerPeriod.ThisMonth), "repair", null, TestContext.Current.CancellationToken);

        Assert.Equal([("Made-Up Port", "3", "3,500"), ("MARKER_beacon", "1", "500")], any.Stops.Select(s => (s.Stop.Text, s.Payments, s.Total)));
        Assert.Equal(("1,000", "2026-11-02"), (any.Stops[0].Median, any.Stops[0].Last));
        Assert.Null(any.UnknownPayments);
        Assert.Equal(("2", "4", "4,000"), (any.Count, any.TotalPayments, any.TotalPaid));
        Assert.Equal([LedgerQueries.OwnPaymentsNote], any.Notes);
        Assert.Equal([("Made-Up Port", "2,000"), ("MARKER_beacon", "500")], repair.Stops.Select(s => (s.Stop.Text, s.Total)));
        Assert.Equal("2", repair.UnknownPayments);
        Assert.Equal([LedgerQueries.OwnPaymentsNote, LedgerQueries.NoKindYetNote], repair.Notes);
        Assert.Contains(LedgerQueries.NoCostNote, (await queries.CostsByStopAsync(new LedgerPeriod(LedgerPeriod.LastMonth), "fuel", null, TestContext.Current.CancellationToken)).Notes);
        var json = LlmAllowList.Bounded(repair);
        Assert.DoesNotContain("MARKERCHANNEL", json, StringComparison.Ordinal);
        Assert.DoesNotContain("MARKERKEY", json, StringComparison.Ordinal);
        Assert.DoesNotContain("OOC_", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunningCostsAndCostsByStop_GiveTheirCountAndTotals_WhichTheCheckPasses()
    {
        var landed = InFlight with { Landed = true, Armistice = "inside", Destination = null };
        var gladius = landed with { Ship = "AEGS_Gladius" };
        LedgerContext Arrived(string to) => InFlight with { Destination = to };
        List<LedgerRecord> records =
        [
            new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0, Channel = "MARKERCHANNEL" },
            new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
            new() { Kind = LedgerKinds.Quantum, Time = T0.AddMinutes(1), State = QuantumStates.Arrived, At = Arrived("Port_A"), Session = T0 },
            Balance(T0.AddMinutes(2), 10_000) with { At = landed },
            Balance(T0.AddMinutes(5), 9_000) with { At = landed },
            Balance(T0.AddMinutes(8), 7_000) with { At = landed },
            new() { Kind = LedgerKinds.Quantum, Time = T0.AddMinutes(20), State = QuantumStates.Arrived, At = Arrived("Port_B"), Session = T0 },
            Balance(T0.AddMinutes(22), 6_500) with { At = gladius },
            Repair(T0.AddMinutes(8), -2_000),
            Repair(T0.AddMinutes(22), -500),
        ];
        var queries = new LedgerQueries(_ => Task.FromResult<IReadOnlyList<LedgerRecord>>(records), TimeZoneInfo.Utc, new FixedTime(T0.AddDays(3)), () => _trip);

        var costs = await queries.RunningCostsAsync(new LedgerPeriod(LedgerPeriod.All), TestContext.Current.CancellationToken);
        var stops = await queries.CostsByStopAsync(new LedgerPeriod(LedgerPeriod.All), "any", null, TestContext.Current.CancellationToken);

        Assert.Equal("2", costs.Count);
        var totals = Assert.IsType<CostTotalsResult>(costs.Totals);
        Assert.Equal(("3,500", "0", "3,500"), (totals.Total, totals.AgainstRuns, totals.OutsideRuns));
        Assert.Equal(new Dictionary<string, string> { [RunningCosts.Repair] = "2,500", [RunningCosts.Unknown] = "1,000" }, totals.ByKind.ToDictionary(k => k.Kind, k => k.Amount));
        Assert.Equal(("2", "3", "3,500"), (stops.Count, stops.TotalPayments, stops.TotalPaid));

        var check = new NumberCheck();
        check.AllowResult(LlmAllowList.Bounded(costs));
        check.AllowResult(LlmAllowList.Bounded(stops));
        Assert.True(check.Passes("Your 2 ships spent 3,500 aUEC, 2,500 of it on repairs, all outside runs."));
        Assert.True(check.Passes("You paid 3 times at 2 stops, 3,500 aUEC in all."));
        Assert.False(check.Passes("You paid 4,000 aUEC."));
    }

    [Fact]
    public async Task EarningsByPlace_ByStopAndByBody_GroupsTheRunsWhereTheirWorkEnded()
    {
        LedgerRecord Arrived(double minutes, string to) =>
            new() { Kind = LedgerKinds.Quantum, Time = T0.AddMinutes(minutes), State = QuantumStates.Arrived, At = InFlight with { Destination = to }, Session = T0 };
        LedgerRecord Contract(double minutes, string id, string state) =>
            new() { Kind = LedgerKinds.Contract, Time = T0.AddMinutes(minutes), State = state, Title = "MARKERTITLE", Issuer = "Crusader Security", Contract = "MARKER" + id, Session = T0 };
        List<LedgerRecord> records =
        [
            new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0, Channel = "MARKERCHANNEL" },
            new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
            Contract(0, "1", ContractStates.Tracked),
            Balance(T0, 1_000),
            Arrived(5, "OOC_Port_A"),
            Balance(T0.AddMinutes(36), 13_437),
            Contract(36, "1", "completed"),
            Contract(40, "2", ContractStates.Tracked),
            Arrived(50, "OOC_Port_B"),
            Balance(T0.AddMinutes(70), 20_000),
            Contract(70, "2", "completed"),
            Contract(80, "3", ContractStates.Tracked),
            Arrived(90, "beacon_42"),
            Balance(T0.AddMinutes(100), 25_000),
            Contract(100, "3", "completed"),
        ];
        var store = new Quartermaster.Places.PlaceIndex(new Quartermaster.Places.PlaceStore(Quartermaster.Places.PlaceStore.CurrentFormat, "LIVE", "made-up", "0.0", "0", T0,
        [
            new("MARKERKEY_Sys", "Made-Up System", Quartermaster.Places.PlaceKind.System, null, true, null, [], []),
            new("MARKERKEY_Star", "Made-Up Star", Quartermaster.Places.PlaceKind.Star, "MARKERKEY_Sys", true, null, [], []),
            new("MARKERKEY_Planet", "Made-Up Planet", Quartermaster.Places.PlaceKind.Planet, "MARKERKEY_Star", true, null, [], []),
            new("MARKERKEY_Port", "Made-Up Port", Quartermaster.Places.PlaceKind.Station, "MARKERKEY_Planet", true, null, [], ["OOC_Port_A", "OOC_Port_B"]),
        ]));
        var queries = new LedgerQueries(_ => Task.FromResult<IReadOnlyList<LedgerRecord>>(records), TimeZoneInfo.Utc, new FixedTime(T0.AddDays(3)), () => _trip, StopNames.Through(() => store), () => store);

        var byStop = await queries.EarningsByPlaceAsync(new LedgerPeriod(LedgerPeriod.All), byBody: false, null, TestContext.Current.CancellationToken);
        var byBody = await queries.EarningsByPlaceAsync(new LedgerPeriod(LedgerPeriod.ThisMonth), byBody: true, null, TestContext.Current.CancellationToken);

        Assert.Equal([("Made-Up Port", (string?)null, "2", "19,000"), ("beacon_42", null, "1", "5,000")], byStop.Places.Select(p => ((string?)p.Stop, (string?)p.Body, p.Runs, p.Profit)));
        Assert.Equal([((string?)null, "Made-Up Planet", "2", "19,000"), ("beacon_42", null, "1", "5,000")], byBody.Places.Select(p => ((string?)p.Stop, (string?)p.Body, p.Runs, p.Profit)));
        Assert.All(byBody.Places, p => Assert.NotNull(p.Rate));
        Assert.Equal(("2", "2"), (byStop.Count, byBody.Count));
        Assert.Equal(LedgerQueries.NoRunNote, (await queries.EarningsByPlaceAsync(new LedgerPeriod(LedgerPeriod.LastMonth), byBody: false, null, TestContext.Current.CancellationToken)).Note);
        NoMarker(LlmAllowList.Bounded(byStop));
        NoMarker(LlmAllowList.Bounded(byBody));
        Assert.DoesNotContain("OOC_", LlmAllowList.Bounded(byStop), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EarningsByPlace_ARunWithNoStop_IsTheGroupNoStop()
    {
        var result = await _queries.EarningsByPlaceAsync(new LedgerPeriod(LedgerPeriod.All), byBody: true, null, TestContext.Current.CancellationToken);

        Assert.Equal((LedgerQueries.NoStop, "1", "12,400"), (Assert.Single(result.Places).Stop, result.Places[0].Runs, result.Places[0].Profit));
    }

    [Fact]
    public void Bounded_AResultOverEightKilobytes_IsCutToFit()
    {
        var group = new EarningsGroup(null, null, GameName.Of(new string('x', 64)), "1", "1", "1.0", null, null, [.. Enumerable.Repeat("12,400", 40)]);
        var result = new EarningsResult("all", "faction", [.. Enumerable.Repeat(group, 20)], null, "20", "1", "1.0", null, null);

        var json = LlmAllowList.Bounded(result);

        Assert.True(System.Text.Encoding.UTF8.GetByteCount(json) <= Quartermaster.Voice.Llm.LlmAllowList.LargestResult);
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.GetProperty("more_groups").GetInt32() > 0);
    }

    private static LedgerRecord Balance(DateTimeOffset time, long value) =>
        new() { Kind = LedgerKinds.Balance, Time = time, Value = value, At = InFlight, Session = T0 };

    /// <summary>The player's label of the entry at <paramref name="entry"/> as a repair.</summary>
    private static LedgerRecord Repair(DateTimeOffset entry, long amount) =>
        new() { Kind = LedgerKinds.Label, Time = T0.AddHours(1), For = "entry", Entry = entry, Amount = amount, Place = "running", Cost = RunningCosts.Repair };

    private static void NoMarker(string json)
    {
        Assert.DoesNotContain("MARKER", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\u202E", json, StringComparison.Ordinal);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
