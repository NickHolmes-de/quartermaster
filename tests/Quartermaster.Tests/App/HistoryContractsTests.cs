using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Store.Sqlite;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// A contract run's faction and difficulty in the store's <c>runs</c> view (ADR 0029), from a made-up ledger of the log's
/// contract records and a made-up store of contracts.
/// </summary>
public sealed class HistoryContractsTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private const string DefinitionId = "1c2d3e4f-5a6b-4c7d-8e9f-0a1b2c3d4e5f";

    private readonly CrewStore _store = CrewStore.Open();

    public void Dispose() => _store.Dispose();

    private static LedgerRecord Contract(int minutes, string state, string definition) => new()
    {
        Kind = LedgerKinds.Contract, Time = T0.AddMinutes(minutes), Session = T0, Game = "LIVE 4.10.0.1", State = state,
        Contract = "0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b", Definition = definition, DefinitionId = DefinitionId, Source = ContractSources.Log,
    };

    private static List<LedgerRecord> Ledger(string definition) =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 },
        new() { Kind = LedgerKinds.SessionInGame, Time = T0.AddSeconds(20), Session = T0 },
        new() { Kind = LedgerKinds.Balance, Time = T0.AddMinutes(1), Session = T0, Value = 1_000, At = new LedgerContext { Seat = "ON_FOOT" } },
        Contract(2, ContractStates.Taken, definition),
        Contract(30, ContractStates.Completed, definition),
        new() { Kind = LedgerKinds.Balance, Time = T0.AddMinutes(30).AddSeconds(1), Session = T0, Value = 21_000, At = new LedgerContext { Seat = "ON_FOOT" } },
    ];

    private (string? Faction, string? Difficulty) Run(string definition, ContractFactions? factions)
    {
        _store.Write(HistoryAdapter.Rows(Ledger(definition), TimeZoneInfo.Utc, null, new ManualTime(T0.AddDays(1)), factions));
        using var reader = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Uri);
        foreach (var (schema, uri) in _store.Databases)
        {
            reader.Execute($"ATTACH '{uri}' AS {schema}");
        }

        reader.Execute(QueryViews.Runs);
        using var statement = reader.Prepare("SELECT faction, difficulty FROM runs");
        Assert.True(statement.Step());
        var row = (statement.GetText(0), statement.GetText(1));
        Assert.False(statement.Step());
        return row;
    }

    [Fact]
    public void Runs_AContractTheStoreKnows_HasTheStoresFactionAndItsDifficultyAsAFixedWord()
    {
        var factions = new ContractFactions([("LIVE", [new StoreContract(DefinitionId, "Example_Bounty_VeryHard", "Example Security")])]);

        Assert.Equal(("Example Security", "very_hard"), Run("Example_Bounty_VeryHard", factions));
    }

    [Fact]
    public void Runs_AContractNoStoreKnows_HasItsGiverAndNoDifficulty()
    {
        Assert.Equal(("Example", null), Run("Example_Delivery", null));
    }
}
