using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Store.Sqlite;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// The store's <c>purchases</c> and <c>losses</c> tables and views, and <c>runs</c>' kills (docs/crew-member-query.md
/// "The Views"), from a made-up ledger of the log's purchase, loss, claim, kill and contract records.
/// </summary>
public sealed class HistoryLossesTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly LedgerContext OnFoot = new() { Seat = "ON_FOOT" };

    private readonly CrewStore _store = CrewStore.Open();

    public void Dispose() => _store.Dispose();

    private static DateTimeOffset At(int minutes, int seconds = 0) => T0.AddMinutes(minutes).AddSeconds(seconds);

    private static LedgerRecord Balance(DateTimeOffset time, long value) =>
        new() { Kind = LedgerKinds.Balance, Time = time, Session = T0, Value = value, At = OnFoot };

    private static LedgerRecord Contract(int minutes, string state, string id) => new()
    {
        Kind = LedgerKinds.Contract, Time = At(minutes), Session = T0, State = state, Contract = id, Source = ContractSources.Log,
        Definition = "Example_Bounty_Hard",
    };

    /// <summary>
    /// A session with a contract completed at 30 minutes, a kill during it, a purchase confirmed by its debit, one with no
    /// debit, a loss with a claim, and a contract that failed with it.
    /// </summary>
    private static List<LedgerRecord> Ledger() =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 },
        new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
        Balance(At(1), 10_000),
        Contract(2, ContractStates.Taken, "a"),
        new() { Kind = LedgerKinds.Kill, Time = At(10), Session = T0, ShipClass = "DRAK_Cutlass_Black" },
        new() { Kind = LedgerKinds.Kill, Time = At(40), Session = T0, ShipClass = "DRAK_Cutlass_Black" },
        Contract(30, ContractStates.Completed, "a"),
        Balance(At(30, 1), 30_000),
        new() { Kind = LedgerKinds.Purchase, Time = At(35), Session = T0, Shop = "Example_Shop", Item = "example_rifle", Quantity = 2, ClientPrice = 250m },
        Balance(At(35, 1), 29_500),
        new() { Kind = LedgerKinds.Purchase, Time = At(36), Session = T0, Shop = "Example_Shop", Item = "unknown_thing", Quantity = 1, ClientPrice = 99m },
        Contract(44, ContractStates.Taken, "b"),
        new() { Kind = LedgerKinds.ShipLost, Time = At(45), Session = T0, ShipClass = "AEGS_Gladius", Reason = "SelfDestruct" },
        Contract(45, ContractStates.Failed, "b") with { Time = At(45, 20) },
        new() { Kind = LedgerKinds.Claim, Time = At(46), Session = T0 },
        Balance(At(46, 5), 27_500),
    ];

    /// <summary>The rows of <paramref name="sql"/> over the views, read through a connection attached to the store.</summary>
    private List<object?[]> Read(string sql)
    {
        var universe = new StoreRows(StoreTables.Universe);
        universe.Add(StoreTables.Items, "example_rifle", "Example Rifle", "WeaponPersonal", 3L, "A", "Military", "Example Arms");
        _store.Write(universe);
        _store.Write(HistoryAdapter.Rows([.. Ledger().OrderBy(record => record.Time)], TimeZoneInfo.Utc, null, new ManualTime(T0.AddDays(1))));
        using var reader = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Uri);
        foreach (var (schema, uri) in _store.Databases)
        {
            reader.Execute($"ATTACH '{uri}' AS {schema}");
        }

        foreach (var view in QueryViews.All)
        {
            reader.Execute(view);
        }

        using var statement = reader.Prepare(sql);
        var rows = new List<object?[]>();
        while (statement.Step())
        {
            var row = new object?[statement.ColumnCount];
            for (var i = 0; i < row.Length; i++)
            {
                row[i] = statement.Kind(i) switch
                {
                    SqliteValueKind.WholeNumber => statement.GetInt64(i),
                    SqliteValueKind.Real => statement.GetDouble(i),
                    SqliteValueKind.Null => null,
                    _ => statement.GetText(i),
                };
            }

            rows.Add(row);
        }

        return rows;
    }

    [Fact]
    public void Purchases_EachWithItsItemsNameWhereAStoreKnowsIt_AndItsPriceOnlyWhereADebitConfirmedIt()
    {
        var rows = Read("SELECT day, shop, item, item_class, item_count, price_auec FROM purchases");

        Assert.Equal(2, rows.Count);
        Assert.Equal(["2026-11-02", "Example_Shop", "Example Rifle", "example_rifle", 2L, 500L], rows[0]);
        Assert.Equal(["2026-11-02", "Example_Shop", null, "unknown_thing", 1L, null], rows[1]);
    }

    [Fact]
    public void Losses_TheLossWithItsReasonClaimFailedContractAndCost()
    {
        var row = Assert.Single(Read("SELECT loss, day, reason, run, claim_auec, failed_count, usual_reward_lost_auec, cost_auec, cost_complete FROM losses"));

        // One paid run of the definition is too few to say what it usually pays, so the cost is the claim's alone, and not whole.
        Assert.Equal([1L, "2026-11-02", "self_destruct", null, 2_000L, 1L, null, 2_000L, StoreTables.No], row);
    }

    [Fact]
    public void Runs_KillCount_CountsOnlyTheKillsDuringTheRunsWork() =>
        Assert.Equal(1L, Assert.Single(Read("SELECT kill_count FROM runs"))[0]);

    [Theory]
    [InlineData("Combat", "combat")]
    [InlineData("Collision", "collision")]
    [InlineData("SelfDestruct", "self_destruct")]
    [InlineData("BoundaryViolation", "boundary")]
    [InlineData("ShipItemCritical", "critical_failure")]
    [InlineData("GameRules", "other")]
    [InlineData(null, null)]
    public void LossReason_IsAFixedWord(string? reason, string? word) => Assert.Equal(word, HistoryAdapter.LossReason(reason));
}
