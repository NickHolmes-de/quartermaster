using Quartermaster.Labelling;
using Quartermaster.Ledger;

namespace Quartermaster.Tests.Labelling;

/// <summary>The ledger and the answers are made up: each test is a short session of questions and answers.</summary>
public sealed class LabelCommandTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly LedgerContext OnFoot = new() { Seat = "ON_FOOT", Armistice = "inside", Monitored = "inside" };
    private static readonly LedgerContext OnThePad = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = true, Armistice = "inside" };

    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-label-").FullName;
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private readonly ManualTime _time = new(T0.AddDays(1));

    public void Dispose()
    {
        _output.Dispose();
        _error.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private string Ledger => Path.Combine(_folder, LedgerFile.FileName);

    private static List<LedgerRecord> Session() =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 },
        new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
    ];

    private static LedgerRecord Balance(int minute, long value, LedgerContext? at = null) =>
        new() { Kind = LedgerKinds.Balance, Time = T0.AddMinutes(minute), Value = value, At = at, Session = T0 };

    private async Task Write(params IEnumerable<LedgerRecord> records) =>
        await LedgerFile.AppendAsync(Ledger, records.SelectMany(record => LedgerFile.Line(record).ToArray()).ToArray(), Task.Delay, TestContext.Current.CancellationToken);

    /// <summary>Runs the command with the answers, one a line.</summary>
    private async Task<int> Run(params string[] answers)
    {
        using var input = new StringReader(string.Join('\n', answers) + (answers.Length > 0 ? "\n" : string.Empty));
        return await LabelCommand.RunAsync(Ledger, input, _output, _error, _time, TimeZoneInfo.Utc, TestContext.Current.CancellationToken);
    }

    private async Task<LedgerLoad> Load() => await LedgerFile.ReadAsync(Ledger, Task.Delay, TestContext.Current.CancellationToken);

    private async Task<LedgerRunSet> Derived() => LedgerRuns.Derive((await Load()).Records);

    /// <summary>Three purchases and a sale, all on foot in an armistice zone: two kinds of entry.</summary>
    private static LedgerRecord[] MiningTrip() =>
    [
        .. Session(),
        Balance(0, 100_000, OnFoot),
        Balance(1, 99_000, OnFoot),
        Balance(2, 98_500, OnFoot),
        Balance(3, 98_000, OnFoot),
        Balance(4, 138_000, OnFoot),
    ];

    [Fact]
    public async Task Run_ThePlayerAnswersForAWholeKind_OneLabelPlacesEveryEntryOfIt()
    {
        await Write(MiningTrip());

        // The debits come first, as the kind with most entries. "Yes, all one thing", then "a cost of mining";
        // then the credit: "the earning of mining".
        var exit = await Run("1", "3", "3");

        Assert.Equal(0, exit);
        Assert.Empty(_error.ToString());
        var labels = (await Load()).Records.Where(record => record.Kind == LedgerKinds.Label).ToList();
        Assert.Equal(2, labels.Count);
        Assert.All(labels, label => Assert.Equal(LabelFor.Kind, label.For));
        Assert.False(labels[0].Match!.Credit);
        Assert.Equal("ON_FOOT", labels[0].Match!.Seat);
        Assert.Equal((LabelPlaces.Run, Activities.Mining, RunParts.Cost), (labels[0].Place, labels[0].Activity, labels[0].Part));
        Assert.True(labels[1].Match!.Credit);
        Assert.Equal(RunParts.Earning, labels[1].Part);
        Assert.Equal(_time.GetUtcNow(), labels[0].Time);

        var set = await Derived();
        Assert.Empty(set.Unplaced);
        var run = Assert.Single(set.Runs);
        Assert.Equal(RunActivity.Mining, run.Activity);
        Assert.Equal(2_000, run.Costs);
        Assert.Equal(40_000, run.Earnings);
        Assert.Contains("2 answers saved.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_TheKindsAreAskedInTheOrderOfTheirEntriesAndTheyAreListedWithTheirContext()
    {
        await Write(MiningTrip());

        await Run("q");

        var text = _output.ToString();
        Assert.Contains("Waiting for a label: 4 entries in 2 kinds.", text, StringComparison.Ordinal);
        Assert.Contains("Kind 1 of 2: a debit, on foot, inside an armistice zone, in monitored space. 3 entries:", text, StringComparison.Ordinal);
        Assert.Contains("  2026-01-01 12:01  -1,000 aUEC", text, StringComparison.Ordinal);
        Assert.Contains("Are these all one thing?", text, StringComparison.Ordinal);
        Assert.True(text.IndexOf("Kind 1 of 2", StringComparison.Ordinal) < text.IndexOf("Kind 2 of 2", StringComparison.Ordinal) || !text.Contains("Kind 2 of 2", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Run_NotAllOneThing_AsksAboutEachEntryAndLabelsEachForItselfOnly()
    {
        await Write(MiningTrip());

        // The debits are not one thing: the first is a cost of trade, the second is skipped, the third is spending kept apart.
        // The credit: skipped.
        await Run("2", "2", "s", "10", "s");

        var labels = (await Load()).Records.Where(record => record.Kind == LedgerKinds.Label).ToList();
        Assert.Equal(2, labels.Count);
        Assert.All(labels, label => Assert.Equal(LabelFor.Entry, label.For));
        Assert.Equal((T0.AddMinutes(1), -1_000L), (labels[0].Entry!.Value, labels[0].Amount!.Value));
        Assert.Equal(Activities.Trade, labels[0].Activity);
        Assert.Equal((T0.AddMinutes(3), -500L), (labels[1].Entry!.Value, labels[1].Amount!.Value));
        Assert.Equal(LabelPlaces.Apart, labels[1].Place);
        Assert.Null(labels[0].Match);

        var set = await Derived();
        Assert.Equal(2, set.Unplaced.Count);
        Assert.Single(set.Apart);
        Assert.Contains("2 answers saved.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_AKindAnsweredEntryByEntry_IsAskedAboutAgainWhenANewEntryOfItComes()
    {
        await Write(MiningTrip());
        await Run("2", "2", "2", "2", "5", "1");
        Assert.DoesNotContain((await Derived()).Unplaced, placed => !placed.Entry.IsCredit);

        await Write(Balance(10, 90_000, OnFoot));
        _output.GetStringBuilder().Clear();
        await Run("q");

        Assert.Contains("Waiting for a label: 1 entry in 1 kind.", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("a debit, on foot", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_Skipping_LeavesTheEntriesUnplacedAndWritesNothing()
    {
        await Write(MiningTrip());
        var before = await File.ReadAllBytesAsync(Ledger, TestContext.Current.CancellationToken);

        await Run("s", "s");

        Assert.Equal(before, await File.ReadAllBytesAsync(Ledger, TestContext.Current.CancellationToken));
        Assert.Equal(4, (await Derived()).Unplaced.Count);
        Assert.Contains("No answer saved.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_QuittingHalfWay_KeepsWhatWasAnsweredAndAsksNoMore()
    {
        await Write(MiningTrip());

        await Run("1", "3", "q");

        Assert.Single((await Load()).Records, record => record.Kind == LedgerKinds.Label);
        Assert.Single((await Derived()).Unplaced);
    }

    [Fact]
    public async Task Run_TheInputEnds_StopsLikeQuitting()
    {
        await Write(MiningTrip());

        var exit = await Run("1", "3");

        Assert.Equal(0, exit);
        Assert.Single((await Load()).Records, record => record.Kind == LedgerKinds.Label);
    }

    [Fact]
    public async Task Run_AnAnswerThatIsNotAChoice_IsAskedAgain()
    {
        await Write(MiningTrip());

        await Run("x", "0", "11", "1", "99", "3", "q");

        Assert.Single((await Load()).Records, record => record.Kind == LedgerKinds.Label);
        Assert.Contains("Type a number from 1 to 2", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Type a number from 1 to 10", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_EveryAnswerIsAppendedAtOnce_AndNoRawEventIsChanged()
    {
        await Write(MiningTrip());
        var before = await File.ReadAllBytesAsync(Ledger, TestContext.Current.CancellationToken);

        await Run("1", "3", "q");

        var after = await File.ReadAllBytesAsync(Ledger, TestContext.Current.CancellationToken);
        Assert.True(after.Length > before.Length);
        Assert.Equal(before, after[..before.Length]);
    }

    [Fact]
    public async Task Run_RunningCostsOfUnknownKind_AreAskedAboutByStopAndEachChargeIsLabelledForItself()
    {
        await Write(
        [
            .. Session(),
            Balance(0, 100_000, OnThePad),
            Balance(1, 99_400, OnThePad),
            Balance(2, 98_000, OnThePad),
            Balance(3, 97_500, OnThePad),
            Balance(60, 90_000, OnThePad),
        ]);

        await Run("1", "3", "s", "2");

        var text = _output.ToString();
        Assert.Contains("4 running costs of a kind the app can't tell, in 2 stops.", text, StringComparison.Ordinal);
        Assert.Contains("AEGS_Example", text, StringComparison.Ordinal);
        var labels = (await Load()).Records.Where(record => record.Kind == LedgerKinds.Label).ToList();
        Assert.Equal(3, labels.Count);
        Assert.All(labels, label => Assert.Equal(LabelFor.Entry, label.For));
        Assert.Equal([RunningCosts.Fuel, RunningCosts.Repair, RunningCosts.Ammunition], labels.Select(label => label.Cost));

        var costs = (await Derived()).RunningCosts;
        Assert.Equal(4, costs.Count);
        Assert.Equal(
            [RunningCostKind.Fuel, RunningCostKind.Repair, RunningCostKind.Unknown, RunningCostKind.Ammunition],
            costs.OrderBy(cost => cost.Entry.Time).Select(cost => cost.Kind));
    }

    [Fact]
    public async Task Run_NothingWaiting_SaysSo()
    {
        await Write([.. Session(), Balance(0, 1_000, new LedgerContext { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = false }), Balance(1, 6_000, new LedgerContext { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = false })]);

        var exit = await Run();

        Assert.Equal(0, exit);
        Assert.Contains("Nothing waits for a label.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_NoLedger_SaysNothingWaitsAndCreatesNoFile()
    {
        var exit = await Run();

        Assert.Equal(0, exit);
        Assert.Contains("Nothing waits for a label.", _output.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Ledger));
    }

    [Fact]
    public async Task Run_TextFromTheGame_IsCleanedBeforeItIsPrinted()
    {
        var context = new LedgerContext { Seat = "ON_FOOT", Destination = "Station\u001b[2J\u001b]52;c;ZGF0YQ==\u0007", Jurisdiction = "UEE" };
        await Write([.. Session(), Balance(0, 1_000, context), Balance(1, 900, context)]);

        await Run("q");

        var text = _output.ToString();
        Assert.Contains("at Station?[2J?]52;c;ZGF0YQ==?", text, StringComparison.Ordinal);
        Assert.DoesNotContain(text, character => character is '\u001b' or '\u0007');
    }

    [Fact]
    public async Task Run_ALedgerThatCantBeRead_SaysSoAndExits1()
    {
        Directory.CreateDirectory(Ledger);

        var exit = await Run("1");

        Assert.Equal(1, exit);
        Assert.Contains("Cannot use the ledger", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_ATornRecord_IsSaidAndTheRestIsAskedAbout()
    {
        await Write(MiningTrip());
        await File.AppendAllTextAsync(Ledger, "{\"kind\":\"balance\",\"val", TestContext.Current.CancellationToken);

        await Run("q");

        Assert.Contains("1 records could not be read and were set aside.", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Waiting for a label", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "ON_FOOT", null, null, "inside", "inside", "a debit, on foot, inside an armistice zone, in monitored space")]
    [InlineData(true, "SEATED", "PILOT", false, null, null, "a credit, seated as the pilot, in flight")]
    [InlineData(false, "SEATED", "PILOT", true, "inside", "outside", "a debit, seated as the pilot, landed, inside an armistice zone, outside monitored space")]
    [InlineData(true, null, null, null, null, null, "a credit")]
    [InlineData(false, "SEATED", "GUNNER", null, "outside", null, "a debit, seated as a gunner, outside an armistice zone")]
    public void Describe_AKind_IsInWords(bool credit, string? seat, string? role, bool? landed, string? armistice, string? monitored, string expected) =>
        Assert.Equal(expected, LabelCommand.Describe(new EntryKind(credit, seat, role, landed, armistice, monitored, null)));

    [Fact]
    public void Parse_TheLabelCommand_HasNoError()
    {
        Assert.Empty(AppCommands.Create().Parse(["label"]).Errors);
        Assert.Empty(AppCommands.Create().Parse(["label", "--keep-open"]).Errors);
        Assert.NotEmpty(AppCommands.Create().Parse(["label", "--nope"]).Errors);
    }
}
