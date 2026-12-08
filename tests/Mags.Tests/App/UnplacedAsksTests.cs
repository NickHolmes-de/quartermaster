using Mags.App;
using Mags.Ledger;
using Mags.Logging;
using Mags.Protocol;

namespace Mags.Tests.App;

/// <summary>The report window's unplaced entries' page, against a ledger file of its own.</summary>
public sealed class UnplacedAsksTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly LedgerContext OnFoot = new() { Seat = "ON_FOOT", Armistice = "inside", Monitored = "inside" };

    private readonly string _folder = Directory.CreateTempSubdirectory("mags-unplaced-").FullName;
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly List<AppMessage.UnplacedEntries> _sent = [];
    private readonly List<Action> _posted = [];
    private readonly UnplacedAsks _asks;

    public UnplacedAsksTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _asks = new UnplacedAsks(
            LedgerRecords.FromFile(Ledger),
            Ledger,
            TimeZoneInfo.Utc,
            new ManualTime(T0.AddDays(1)),
            _posted.Add,
            message => _sent.Add(Assert.IsType<AppMessage.UnplacedEntries>(message)),
            _log);
    }

    private string Ledger => Path.Combine(_folder, LedgerFile.FileName);

    public void Dispose()
    {
        _asks.Dispose();
        _log.Dispose();
        _logText.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private static LedgerRecord Balance(int minute, long value) =>
        new() { Kind = LedgerKinds.Balance, Time = T0.AddMinutes(minute), Value = value, At = OnFoot, Session = T0 };

    /// <summary>Two purchases and a sale on foot: a kind of debits and a kind of one credit.</summary>
    private async Task WriteTripAsync()
    {
        LedgerRecord[] records =
        [
            new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 },
            new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
            Balance(0, 100_000),
            Balance(1, 99_000),
            Balance(2, 98_500),
            Balance(4, 138_000),
        ];
        await LedgerFile.AppendAsync(Ledger, records.SelectMany(record => LedgerFile.Line(record).ToArray()).ToArray(), Task.Delay, TestContext.Current.CancellationToken);
    }

    /// <summary>Waits for the work, then runs what it posted, as the app's loop would.</summary>
    private async Task WorkedAsync()
    {
        await _asks.Working;
        foreach (var posted in _posted.ToArray())
        {
            posted();
        }

        _posted.Clear();
    }

    private async Task<List<LedgerRecord>> LabelsAsync() =>
        [.. (await LedgerFile.ReadAsync(Ledger, Task.Delay, TestContext.Current.CancellationToken)).Records.Where(record => record.Kind == LedgerKinds.Label)];

    [Fact]
    public async Task Label_AnAnswerOffered_IsAppendedAsALabel_AndTheListIsSentAgainWithoutIt()
    {
        await WriteTripAsync();
        _asks.List();
        await WorkedAsync();
        var list = Assert.Single(_sent);

        _asks.Label(list.Listing, list.Kinds[0].Id, LabelChoice.MiningCost);
        await WorkedAsync();

        var label = Assert.Single(await LabelsAsync());
        Assert.Equal((LabelFor.Kind, LabelPlaces.Run, Activities.Mining, RunParts.Cost), (label.For, label.Place, label.Activity, label.Part));
        Assert.Equal(T0.AddDays(1), label.Time);
        Assert.Equal(2, _sent.Count);
        Assert.Equal(list.Listing + 1, _sent[1].Listing);
        Assert.True(Assert.Single(_sent[1].Kinds).Credit);
    }

    [Fact]
    public async Task Label_AnEntryOnItsOwn_LabelsThatEntryAlone()
    {
        await WriteTripAsync();
        _asks.List();
        await WorkedAsync();
        var list = Assert.Single(_sent);

        _asks.Label(list.Listing, list.Kinds[0].Entries[1].Id, LabelChoice.SpendingApart);
        await WorkedAsync();

        var label = Assert.Single(await LabelsAsync());
        Assert.Equal((LabelFor.Entry, T0.AddMinutes(2), -500L), (label.For, label.Entry, label.Amount));
        Assert.Equal([1, 1], _sent[1].Kinds.Select(kind => kind.Entries.Count));
    }

    [Fact]
    public async Task Label_ToAListSinceReplaced_IsRefused_AndTheListIsSentAgain()
    {
        await WriteTripAsync();
        _asks.List();
        await WorkedAsync();
        _asks.List();
        await WorkedAsync();

        _asks.Label(_sent[0].Listing, _sent[0].Kinds[0].Id, LabelChoice.MiningCost);
        await WorkedAsync();

        Assert.Empty(await LabelsAsync());
        Assert.Equal(3, _sent.Count);
        Assert.Contains("A label was refused, since its list was replaced", _logText.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(LabelChoice.MiningEarning)]
    [InlineData(LabelChoice.RunningFuel)]
    public async Task Label_AChoiceNotOfferedForIt_OrAnIdNotListed_IsRefused(LabelChoice choice)
    {
        await WriteTripAsync();
        _asks.List();
        await WorkedAsync();
        var list = Assert.Single(_sent);

        // An earning for the debits' kind, and a choice for an ID the list did not hold.
        _asks.Label(list.Listing, choice == LabelChoice.MiningEarning ? list.Kinds[0].Id : 999, choice);
        await WorkedAsync();

        Assert.Empty(await LabelsAsync());
        Assert.Contains("A label was refused, since its answer is not one offered for it", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Label_ASecondAnswerToTheSameList_IsRefused()
    {
        await WriteTripAsync();
        _asks.List();
        await WorkedAsync();
        var list = Assert.Single(_sent);

        _asks.Label(list.Listing, list.Kinds[0].Id, LabelChoice.MiningCost);
        _asks.Label(list.Listing, list.Kinds[0].Entries[0].Id, LabelChoice.TradeCost);
        await WorkedAsync();

        Assert.Equal(RunParts.Cost, Assert.Single(await LabelsAsync()).Part);
        Assert.Equal(LabelFor.Kind, Assert.Single(await LabelsAsync()).For);
    }

    [Fact]
    public async Task Label_ThatCannotBeWritten_IsLogged_AndTheListIsSentAgain()
    {
        await WriteTripAsync();
        var sent = new List<AppMessage>();
        using var asks = new UnplacedAsks(
            LedgerRecords.FromFile(Ledger),
            // A folder, which no line can be appended to.
            _folder,
            TimeZoneInfo.Utc,
            new ManualTime(T0.AddDays(1)),
            work => work(),
            sent.Add,
            _log);
        asks.List();
        await asks.Working;
        var list = Assert.IsType<AppMessage.UnplacedEntries>(Assert.Single(sent));

        asks.Label(list.Listing, list.Kinds[0].Id, LabelChoice.MiningCost);
        await asks.Working;

        Assert.Equal(2, sent.Count);
        Assert.Contains("A label from the report window could not be written", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_OnceStopped_DoesNothing()
    {
        await WriteTripAsync();
        _asks.Stop();

        _asks.List();
        await WorkedAsync();

        Assert.Empty(_sent);
    }
}
