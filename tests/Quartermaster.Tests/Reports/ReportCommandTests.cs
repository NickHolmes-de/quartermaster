using Quartermaster.Ledger;
using Quartermaster.Reports;

namespace Quartermaster.Tests.Reports;

/// <summary>The ledger is made up.</summary>
public sealed class ReportCommandTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly LedgerContext InFlight = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = false };

    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-report-").FullName;
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private readonly ManualTime _time = new(T0.AddHours(5));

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

    private static LedgerRecord Balance(DateTimeOffset time, long value, LedgerContext? at = null) =>
        new() { Kind = LedgerKinds.Balance, Time = time, Value = value, At = at, Session = T0 };

    private async Task Write(params IEnumerable<LedgerRecord> records)
    {
        var bytes = records.SelectMany(record => LedgerFile.Line(record).ToArray()).ToArray();
        await LedgerFile.AppendAsync(Ledger, bytes, Task.Delay, TestContext.Current.CancellationToken);
    }

    private async Task<int> Run() =>
        await ReportCommand.RunAsync(Ledger, _output, _error, _time, TimeZoneInfo.Utc, TestContext.Current.CancellationToken);

    private string[] Lines() => _output.ToString().ReplaceLineEndings("\n").Split('\n');

    [Fact]
    public async Task Run_ARunningCost_IsPrintedByShipAndKindWithTheHoursFlown()
    {
        var onThePad = new LedgerContext { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = true, Armistice = "inside", Mode = "REFUEL" };
        await Write(
        [
            .. Session(),
            Balance(T0, 1_000, InFlight),
            Balance(T0.AddHours(1), 51_000, InFlight),
            new LedgerRecord { Kind = LedgerKinds.Landing, Time = T0.AddHours(1), Session = T0, At = onThePad },
            Balance(T0.AddHours(1).AddMinutes(1), 50_400, onThePad),
        ]);

        var exit = await Run();

        Assert.Equal(0, exit);
        var lines = Lines();
        var at = Array.IndexOf(lines, "Running costs by ship, all time");
        Assert.True(at > 0);
        Assert.Equal("  AEGS_Example  600 aUEC  fuel 600  1.0 h flown  600 aUEC/h flown  600 against runs", lines[at + 1]);
        Assert.Contains("Running costs by ship, 2026-01", lines);
        Assert.Contains("  2026-01-01 12:00  contract  AEGS_Example  faction unknown  1.0 h  +49,400 aUEC  after 600 running costs  49,400 aUEC/h", lines);
    }

    [Fact]
    public async Task Run_Legs_ArePrintedByShipAndRouteWithTheUnnamedAndSpoiledOnes()
    {
        static LedgerContext Seated(bool landed, double hydrogen, string? destination = null) =>
            new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = landed, Power = true, Hydrogen = hydrogen, Destination = destination };
        static LedgerRecord Record(string kind, int minutes, LedgerContext? at = null, string? state = null) =>
            new() { Kind = kind, Time = T0.AddMinutes(minutes), Game = "LIVE 4.10.0.1", Session = T0, At = at, State = state };
        await Write(
        [
            .. Session(),

            // Unnamed: the first departure of the session, from the hangar.
            Record(LedgerKinds.Landing, 1, Seated(landed: false, 0.9)),
            Record(LedgerKinds.Quantum, 2, Seated(landed: false, 0.9, "Example\u001b[2J Station"), QuantumStates.Targeted),
            Record(LedgerKinds.Quantum, 3, Seated(landed: false, 0.9, "Example\u001b[2J Station"), QuantumStates.Arrived),
            Record(LedgerKinds.Landing, 5, Seated(landed: true, 0.8)),

            // Counted: the station to the outpost, 0.8 less 0.68.
            Record(LedgerKinds.Landing, 10, Seated(landed: false, 0.8)),
            Record(LedgerKinds.Quantum, 11, Seated(landed: false, 0.8, "Example Outpost"), QuantumStates.Targeted),
            Record(LedgerKinds.Quantum, 12, Seated(landed: false, 0.7, "Example Outpost"), QuantumStates.Arrived),
            Record(LedgerKinds.Landing, 14, Seated(landed: true, 0.68)),

            // Cut short.
            Record(LedgerKinds.Landing, 20, Seated(landed: false, 0.68)),
            Record(LedgerKinds.SessionEnd, 25),
        ]);

        await Run();

        var lines = Lines();
        var at = Array.IndexOf(lines, "Fuel between stops, as a share of the tank");
        Assert.True(at > 0);
        Assert.Equal("  AEGS_Example  Example?[2J Station to Example Outpost  hydrogen  1 leg  legs 12.0%", lines[at + 1]);
        Assert.Contains("Legs with an unnamed stop, in no route's figure", lines);
        Assert.Contains("  2026-01-01 12:01  AEGS_Example  unnamed to Example?[2J Station  hydrogen 10.0%", lines);
        Assert.Contains("Spoiled legs, in no figure: 1 cut short.", lines);
        Assert.DoesNotContain(_output.ToString(), character => character == '\u001b');
    }

    [Fact]
    public async Task Run_AStoreOfPlaces_NamesTheStopsItKnows_AndLeavesTheRestAsKept()
    {
        static LedgerContext Seated(bool landed, double hydrogen, string? destination = null) =>
            new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = landed, Power = true, Hydrogen = hydrogen, Destination = destination };
        static LedgerRecord Record(string kind, int minutes, LedgerContext? at = null, string? state = null) =>
            new() { Kind = kind, Time = T0.AddMinutes(minutes), Game = "LIVE 4.10.0.1", Session = T0, At = at, State = state };
        var store = Places.TestPlaces.Store();
        Quartermaster.App.UniverseFile.Write(
            Quartermaster.App.UniverseFile.PathFor(_folder, "LIVE"),
            store with { Places = [.. store.Places.Select(p => p.Key == "HaldenPoint" ? p with { EntityNames = ["OOC_Example_Outpost"] } : p)] });
        await Write(
        [
            .. Session(),
            Record(LedgerKinds.Landing, 1, Seated(landed: false, 0.9)),
            Record(LedgerKinds.Quantum, 2, Seated(landed: false, 0.9, "LOC_Example_Station"), QuantumStates.Targeted),
            Record(LedgerKinds.Quantum, 3, Seated(landed: false, 0.9, "LOC_Example_Station"), QuantumStates.Arrived),
            Record(LedgerKinds.Landing, 5, Seated(landed: true, 0.8)),
            Record(LedgerKinds.Landing, 10, Seated(landed: false, 0.8)),
            Record(LedgerKinds.Quantum, 11, Seated(landed: false, 0.8, "OOC_Example_Outpost"), QuantumStates.Targeted),
            Record(LedgerKinds.Quantum, 12, Seated(landed: false, 0.7, "OOC_Example_Outpost"), QuantumStates.Arrived),
            Record(LedgerKinds.Landing, 14, Seated(landed: true, 0.68)),
            Record(LedgerKinds.SessionEnd, 25),
        ]);

        await Run();

        var lines = Lines();
        Assert.Contains("  AEGS_Example  LOC_Example_Station to Halden Point  hydrogen  1 leg  legs 12.0%", lines);
        Assert.Contains("  2026-01-01 12:01  AEGS_Example  unnamed to LOC_Example_Station  hydrogen 10.0%", lines);
        Assert.DoesNotContain("OOC_Example_Outpost", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_ARouteFlownOnTwoVersions_NamesThemWithNoControlCharacterFromTheGameField()
    {
        static LedgerContext Seated(bool landed, double hydrogen, string? destination = null) =>
            new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = landed, Power = true, Hydrogen = hydrogen, Destination = destination };
        static LedgerRecord Record(string kind, int minutes, LedgerContext? at = null, string? state = null, string game = "LIVE 4.9.0.1") =>
            new() { Kind = kind, Time = T0.AddMinutes(minutes), Game = game, Session = T0, At = at, State = state };
        IEnumerable<LedgerRecord> Leg(int minutes, double hydrogen, string to, string game) =>
        [
            Record(LedgerKinds.Landing, minutes, Seated(landed: false, hydrogen), game: game),
            Record(LedgerKinds.Quantum, minutes + 1, Seated(landed: false, hydrogen, to), QuantumStates.Targeted, game),
            Record(LedgerKinds.Quantum, minutes + 2, Seated(landed: false, hydrogen, to), QuantumStates.Arrived, game),
            Record(LedgerKinds.Landing, minutes + 4, Seated(landed: true, hydrogen - 0.1), game: game),
        ];

        await Write(
        [
            .. Session(),
            .. Leg(1, 0.9, "Example Station", "LIVE 4.9.0.1"),
            .. Leg(10, 0.8, "Example Outpost", "LIVE 4.9.0.1"),
            .. Leg(20, 0.7, "Example Station", "LIVE 4.9.0.1"),
            .. Leg(30, 0.6, "Example Outpost", "LIVE\u001b[2J 4.10.0.1"),
            Record(LedgerKinds.SessionEnd, 40),
        ]);

        await Run();

        Assert.Contains(Lines(), line => line.StartsWith("  AEGS_Example  Example Station to Example Outpost", StringComparison.Ordinal) && line.EndsWith("flown on 4.9, 4.10", StringComparison.Ordinal));
        Assert.DoesNotContain(_output.ToString(), character => character == '\u001b');
    }

    [Fact]
    public async Task Run_ALedgerWithOneRun_PrintsItsFiguresByActivityShipAndFaction()
    {
        await Write([.. Session(), Balance(T0, 1_000, InFlight), Balance(T0.AddHours(1), 51_000, InFlight)]);

        var exit = await Run();

        Assert.Equal(0, exit);
        Assert.Empty(_error.ToString());
        Assert.Equal(
            [
                "Quartermaster report",
                string.Empty,
                "Read 4 records.",
                string.Empty,
                "aUEC per hour, all time",
                "  By activity",
                "    contract  1 run  1.0 h  +50,000 aUEC  50,000 aUEC/h  runs 50,000",
                "  By ship",
                "    AEGS_Example  1 run  1.0 h  +50,000 aUEC  50,000 aUEC/h  runs 50,000",
                "  By contract faction",
                "    faction unknown  1 run  1.0 h  +50,000 aUEC  50,000 aUEC/h  runs 50,000",
                "  By contract difficulty",
                "    difficulty unknown  1 run  1.0 h  +50,000 aUEC  50,000 aUEC/h  runs 50,000",
                string.Empty,
                "aUEC per hour, 2026-01",
                "  By activity",
                "    contract  1 run  1.0 h  +50,000 aUEC  50,000 aUEC/h  runs 50,000",
                "  By ship",
                "    AEGS_Example  1 run  1.0 h  +50,000 aUEC  50,000 aUEC/h  runs 50,000",
                "  By contract faction",
                "    faction unknown  1 run  1.0 h  +50,000 aUEC  50,000 aUEC/h  runs 50,000",
                "  By contract difficulty",
                "    difficulty unknown  1 run  1.0 h  +50,000 aUEC  50,000 aUEC/h  runs 50,000",
                string.Empty,
                "The runs behind these figures",
                "  2026-01-01 12:00  contract  AEGS_Example  faction unknown  1.0 h  +50,000 aUEC  50,000 aUEC/h",
                string.Empty,
            ],
            Lines());
    }

    [Fact]
    public async Task Run_NoLedgerYet_SaysNoRunHasClosedAndExits0()
    {
        var exit = await Run();

        Assert.Equal(0, exit);
        Assert.Contains("Read 0 records.", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("No run has closed yet", _output.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Ledger));
    }

    [Fact]
    public async Task Run_NeverWritesTheLedger()
    {
        await Write([.. Session(), Balance(T0, 1_000, InFlight), Balance(T0.AddHours(1), 51_000, InFlight)]);
        var before = await File.ReadAllBytesAsync(Ledger, TestContext.Current.CancellationToken);
        var written = File.GetLastWriteTimeUtc(Ledger);

        await Run();

        Assert.Equal(before, await File.ReadAllBytesAsync(Ledger, TestContext.Current.CancellationToken));
        Assert.Equal(written, File.GetLastWriteTimeUtc(Ledger));
    }

    [Fact]
    public async Task Run_ATornRecord_IsSetAsideAndSaid()
    {
        await Write([.. Session(), Balance(T0, 1_000, InFlight)]);
        await File.AppendAllTextAsync(Ledger, "{\"kind\":\"balance\",\"for", TestContext.Current.CancellationToken);

        await Run();

        Assert.Contains("Read 3 records; 1 could not be read and was set aside.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_EntriesNoRuleAndNoLabelPlace_AreCountedAndTheLabelCommandIsNamed()
    {
        var onFoot = new LedgerContext { Seat = "ON_FOOT" };
        await Write([.. Session(), Balance(T0, 1_000, onFoot), Balance(T0.AddMinutes(1), 900, onFoot), Balance(T0.AddMinutes(2), 800, onFoot)]);

        await Run();

        Assert.Contains("2 entries wait for a label: run `quartermaster label` to answer.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_AChangeAcrossAGap_IsReportedAsMadeWhileNotRecordedAndInNoRun()
    {
        await Write(
        [
            .. Session(),
            Balance(T0, 1_000, InFlight),
            new LedgerRecord { Kind = LedgerKinds.AppStop, Time = T0.AddMinutes(1), Session = T0 },
            Balance(T0.AddMinutes(30), 6_000, InFlight),
        ]);

        await Run();

        Assert.Contains("1 change was made while the app was not recording, +5,000 aUEC in all. They are in no run.", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("No run has closed yet", _output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("ended within them", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_AContractThatEndedAcrossAGap_IsCountedWithTheChangesNotRecorded()
    {
        await Write(
        [
            .. Session(),
            Balance(T0, 1_000, InFlight),
            new LedgerRecord { Kind = LedgerKinds.AppStop, Time = T0.AddMinutes(1), Session = T0 },
            new LedgerRecord
            {
                Kind = LedgerKinds.Contract, Time = T0.AddMinutes(10), Session = T0, State = ContractStates.Completed,
                Contract = "0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b", Source = ContractSources.Log,
            },
            new LedgerRecord { Kind = LedgerKinds.AppStart, Time = T0.AddMinutes(20), Session = T0 },
            Balance(T0.AddMinutes(30), 6_000, InFlight),
        ]);

        await Run();

        Assert.Contains("1 contract ended within them, and is in no run either.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_TextFromTheGameWithEscapeSequencesAndBidirectionalControls_IsCleanedBeforeItIsPrinted()
    {
        var onFoot = new LedgerContext { Seat = "ON_FOOT" };
        var title = "Deliver\u001b[2J\u001b]52;c;ZGF0YQ==\u0007 " + char.ConvertFromUtf32(0x202E) + "evil";
        await Write(
        [
            .. Session(),
            new LedgerRecord { Kind = LedgerKinds.Contract, Time = T0, State = ContractStates.Tracked, Title = title, Issuer = "Guild\u009b31m", Session = T0 },
            Balance(T0, 1_000, onFoot),
            new LedgerRecord { Kind = LedgerKinds.Contract, Time = T0.AddHours(1), State = "completed", Title = title, Issuer = "Guild\u009b31m", Session = T0 },
            Balance(T0.AddHours(1), 11_000, new LedgerContext { Seat = "ON_FOOT", Contract = new LedgerContractRef { Title = "Ship\u001b[0m" } }),
        ]);

        await Run();

        var text = _output.ToString();
        Assert.Contains("Deliver?[2J?]52;c;ZGF0YQ==? ?evil", text, StringComparison.Ordinal);
        Assert.Contains("Guild?31m", text, StringComparison.Ordinal);
        Assert.DoesNotContain(text, character => character is '\u001b' or '\u0007' or '\u009b' || character == (char)0x202E);
    }

    [Fact]
    public async Task Run_AnOpenRun_ShowsItsCostsSoFarAndItsAge()
    {
        var cost = new LedgerMatch { Credit = false, Seat = "ON_FOOT" };
        var onFoot = new LedgerContext { Seat = "ON_FOOT" };
        await Write(
        [
            .. Session(),
            Balance(T0, 100_000, onFoot),
            Balance(T0.AddHours(1), 99_000, onFoot),
            new LedgerRecord { Kind = LedgerKinds.Label, Time = T0.AddHours(2), For = LabelFor.Kind, Match = cost, Place = LabelPlaces.Run, Activity = Activities.Contract, Part = RunParts.Cost },
        ]);

        await Run();

        Assert.Contains("Open runs, with costs and no earning yet, in no figure", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("  2026-01-01 13:00  contract  1,000 aUEC of costs so far  4.0 h old", Lines());
    }

    [Fact]
    public async Task Run_TheTimesAreInThePcsLocalTime()
    {
        await Write([.. Session(), Balance(T0, 1_000, InFlight), Balance(T0.AddHours(1), 51_000, InFlight)]);
        var plusTwo = TimeZoneInfo.CreateCustomTimeZone("plus-two", TimeSpan.FromHours(2), "plus two", "plus two");

        await ReportCommand.RunAsync(Ledger, _output, _error, _time, plusTwo, TestContext.Current.CancellationToken);

        Assert.Contains("  2026-01-01 14:00  contract", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_ALedgerThatCantBeRead_SaysSoAndExits1()
    {
        Directory.CreateDirectory(Ledger);

        var exit = await Run();

        Assert.Equal(1, exit);
        Assert.Contains("Cannot read the ledger", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_TheReportCommandAndItsOption_HasNoError()
    {
        Assert.Empty(AppCommands.Create().Parse(["report"]).Errors);
        Assert.Empty(AppCommands.Create().Parse(["report", "--keep-open"]).Errors);
        Assert.NotEmpty(AppCommands.Create().Parse(["report", "--nope"]).Errors);
    }
}
