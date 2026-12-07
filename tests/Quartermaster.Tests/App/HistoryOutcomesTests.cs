using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Store.Sqlite;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// The money figures the views show are never below 0, each with its word (ADR 0042), from a made-up ledger whose one
/// run lost money.
/// </summary>
public sealed class HistoryOutcomesTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly LedgerContext InFlight = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = false };
    private static readonly LedgerContext OnThePad = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = true, Armistice = "inside" };

    private readonly CrewStore _store = CrewStore.Open();

    public void Dispose() => _store.Dispose();

    private static LedgerRecord Balance(int minutes, long value, LedgerContext at) =>
        new() { Kind = LedgerKinds.Balance, Time = T0.AddMinutes(minutes), Session = T0, Value = value, At = at };

    /// <summary>
    /// A session with one run of an hour that earned 1,000 aUEC, and 7,000 paid at the stop after it, which counts
    /// against it, so that it ended 6,000 down.
    /// </summary>
    private static List<LedgerRecord> Ledger() =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 },
        new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
        Balance(0, 10_000, InFlight),
        Balance(60, 11_000, InFlight),
        new() { Kind = LedgerKinds.Landing, Time = T0.AddMinutes(65), Session = T0, At = OnThePad },
        Balance(66, 4_000, OnThePad),
    ];

    /// <summary>The one row of <paramref name="sql"/> over the views, read through a connection attached to the store.</summary>
    private object?[] ReadOne(string sql)
    {
        _store.Write(HistoryAdapter.Rows(Ledger(), TimeZoneInfo.Utc, null, new ManualTime(T0.AddDays(1))));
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
        Assert.True(statement.Step());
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

        Assert.False(statement.Step());
        return row;
    }

    [Fact]
    public void Runs_ALosingRun_IsShownAboveZeroWithTheWordLoss() =>
        Assert.Equal([6_000.0, 6_000.0, "loss"], ReadOne("SELECT CAST(profit_auec AS REAL), CAST(rate_per_hour AS REAL), outcome FROM runs"));

    [Fact]
    public void ShipMonths_ALosingMonth_IsShownAboveZeroWithTheWordLoss() =>
        Assert.Equal([6_000L, "loss", 6_000L, "loss"], ReadOne("SELECT profit_auec, outcome, profit_after_running_costs_auec, outcome_after_running_costs FROM ship_months"));
}
