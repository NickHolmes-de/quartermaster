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
        NoMarker(Answers.Bounded(result));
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
    public async Task RecentRuns_GivesTheRunWithItsLocalDate()
    {
        var result = await _queries.RecentRunsAsync(5, null, TestContext.Current.CancellationToken);

        var run = Assert.Single(result.Runs);
        Assert.Equal(("contract", "Cutlass Black", "Crusader Security", "2026-11-02", "12,400", "0.6", "20,700", "0"), (run.Activity, run.Ship, run.Faction, run.Date, run.Profit, run.Hours, run.Rate, run.RunningCosts));
        NoMarker(Answers.Bounded(result));
        Assert.Empty((await _queries.RecentRunsAsync(5, "mining", TestContext.Current.CancellationToken)).Runs);
    }

    [Fact]
    public async Task RunningCostsAndStatus_HoldNoMarker()
    {
        var costs = await _queries.RunningCostsAsync(new LedgerPeriod(LedgerPeriod.All), TestContext.Current.CancellationToken);
        var status = await _queries.StatusAsync(TestContext.Current.CancellationToken);

        NoMarker(Answers.Bounded(costs));
        NoMarker(Answers.Bounded(status));
        Assert.Equal("0", status.WaitingForLabel);
    }

    [Fact]
    public void Bounded_AResultOverEightKilobytes_IsCutToFit()
    {
        var group = new EarningsGroup(null, null, new string('x', 64), "1", "1", "1.0", null, null, [.. Enumerable.Repeat("12,400", 40)]);
        var result = new EarningsResult("all", "faction", [.. Enumerable.Repeat(group, 20)], null, "20", "1", "1.0", null, null);

        var json = Answers.Bounded(result);

        Assert.True(System.Text.Encoding.UTF8.GetByteCount(json) <= Quartermaster.Voice.Llm.LlmAllowList.LargestResult);
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.GetProperty("more_groups").GetInt32() > 0);
    }

    private static LedgerRecord Balance(DateTimeOffset time, long value) =>
        new() { Kind = LedgerKinds.Balance, Time = time, Value = value, At = InFlight, Session = T0 };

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
