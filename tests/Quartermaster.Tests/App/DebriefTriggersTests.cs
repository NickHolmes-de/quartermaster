using Quartermaster.App;
using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Tests.Voice;
using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.App;

public sealed class DebriefTriggersTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly LedgerContext InFlight = new() { Seat = Seats.Seated, Role = CrewRoles.Pilot, Ship = "DRAK_Cutlass_Black", Landed = false };

    private readonly List<LedgerRecord> _records =
    [
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 },
        new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
        Balance(T0, 1_000),
        Balance(T0.AddMinutes(36), 13_437),
    ];

    /// <summary>What was said, by its case of <see cref="Saying"/>.</summary>
    private readonly List<object> _said = [];
    private readonly StringWriter _logText = new();
    private readonly TimerTime _time = new();
    private readonly DebriefTriggers _triggers;
    private bool _wanted = true;

    public DebriefTriggersTests()
    {
        var log = new AppLog(_logText, TimeProvider.System, profile: null);
        var time = new TimerTime();
        var debriefs = new Debriefs(new LlmSender(new FakeLlmClient(), new FakeKeyStore(), time, log), new ExchangeBudget(TimeProvider.System), s => _said.Add(s.Value!), time, log);
        _triggers = new DebriefTriggers(_ => Task.FromResult<IReadOnlyList<LedgerRecord>>(_records), debriefs, TimeZoneInfo.Utc, _time, action => action(), () => _wanted, log);
    }

    public void Dispose()
    {
        _triggers.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public async Task RunClosed_DebriefsTheRunOnce()
    {
        await _triggers.RunClosedAsync(TestContext.Current.CancellationToken);
        await _triggers.RunClosedAsync(TestContext.Current.CancellationToken);

        var spoken = Assert.IsType<TextSaying>(Assert.Single(_said));
        Assert.Equal("Contract run done. Profit 12,400 aUEC in 0.6 hours, 20,700 an hour.", spoken.Text);
    }

    [Fact]
    public async Task SessionEnded_AsLeftWithARun_IsDebriefedOnce()
    {
        _records.Add(new() { Kind = LedgerKinds.SessionEnd, Time = T0.AddMinutes(90), Session = T0, How = "left" });

        await _triggers.SessionEndedAsync(TestContext.Current.CancellationToken);
        await _triggers.SessionEndedAsync(TestContext.Current.CancellationToken);

        var spoken = Assert.IsType<TextSaying>(Assert.Single(_said));
        Assert.Equal("Session over: 1.5 hours, 1 run, profit 12,400 aUEC, 8,290 an hour.", spoken.Text);
    }

    [Fact]
    public async Task SessionEnded_AfterACrash_GetsNone()
    {
        _records.Add(new() { Kind = LedgerKinds.SessionEnd, Time = T0.AddMinutes(90), Session = T0, How = "game_stopped" });

        await _triggers.SessionEndedAsync(TestContext.Current.CancellationToken);

        Assert.Empty(_said);
    }

    [Fact]
    public async Task Requested_GivesTheLastRun_OrTheSession()
    {
        await _triggers.RequestedAsync(session: false, TestContext.Current.CancellationToken);
        await _triggers.RequestedAsync(session: true, TestContext.Current.CancellationToken);

        Assert.StartsWith("Contract run done.", Assert.IsType<TextSaying>(_said[0]).Text, StringComparison.Ordinal);
        Assert.StartsWith("Session over:", Assert.IsType<TextSaying>(_said[1]).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Balance_ARise_LooksForTheRunsDebriefTwoMinutesLater()
    {
        _triggers.Balance(new ReadingValue(1_000, T0));
        Assert.Equal(0, _time.Pending);

        _triggers.Balance(new ReadingValue(13_437, T0.AddMinutes(36)));
        Assert.Equal(DebriefWaits.RunWait, _time.LastDue);
        _time.FireAll();
        await _triggers.Giving;

        Assert.StartsWith("Contract run done.", Assert.IsType<TextSaying>(Assert.Single(_said)).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Balance_AFallOrAnUnknown_IsNoCredit()
    {
        _triggers.Balance(new ReadingValue(1_000, T0));
        _triggers.Balance(new ReadingValue(500, T0));
        _triggers.Balance(null);
        _triggers.Balance(new ReadingValue(500, T0));

        Assert.Equal(0, _time.Pending);
    }

    [Fact]
    public void Balance_TheFirstAfterTheStreamWentDown_IsANewBaselineAndNoCredit()
    {
        _triggers.Balance(new ReadingValue(1_000, T0));
        _triggers.Balance(null);
        _triggers.Took(new StreamChanged(Up: false));
        _triggers.Took(new StreamChanged(Up: true));
        _triggers.Balance(new ReadingValue(5_000, T0));
        Assert.Equal(0, _time.Pending);

        _triggers.Balance(new ReadingValue(6_000, T0));
        Assert.Equal(1, _time.Pending);
        Assert.Equal(DebriefWaits.RunWait, _time.LastDue);
    }

    [Fact]
    public void Balance_ARiseAcrossAnUnknownWhileTheStreamIsUp_IsACredit()
    {
        _triggers.Balance(new ReadingValue(1_000, T0));
        _triggers.Balance(null);
        _triggers.Balance(new ReadingValue(5_000, T0));

        Assert.Equal(1, _time.Pending);
        Assert.Equal(DebriefWaits.RunWait, _time.LastDue);
    }

    [Fact]
    public void Balance_NotWanted_StartsNoWait()
    {
        _wanted = false;

        _triggers.Balance(new ReadingValue(1_000, T0));
        _triggers.Balance(new ReadingValue(2_000, T0));

        Assert.Equal(0, _time.Pending);
    }

    [Theory]
    [InlineData("left", true)]
    [InlineData("quit", true)]
    [InlineData("joined", false)]
    [InlineData("in game", false)]
    public void Took_ASessionsEnd_StartsItsWait_OnlyAsLeftOrQuit(string phase, bool waits)
    {
        GameEvent input = phase switch
        {
            "left" => new ServerLeft(T0),
            "quit" => new GameQuit(T0),
            "joined" => new ServerJoined(T0),
            _ => new InUniverse(T0),
        };

        _triggers.Took(input);

        Assert.Equal(waits ? 1 : 0, _time.Pending);
    }

    [Fact]
    public async Task Took_LeftAndTheWaitEnds_DebriefsTheSession()
    {
        _records.Add(new() { Kind = LedgerKinds.SessionEnd, Time = T0.AddMinutes(90), Session = T0, How = "left" });

        _triggers.Took(new ServerLeft(T0.AddMinutes(90)));
        Assert.Equal(DebriefWaits.SessionEndWait, _time.LastDue);
        _time.FireAll();
        await _triggers.Giving;

        Assert.StartsWith("Session over:", Assert.IsType<TextSaying>(Assert.Single(_said)).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Requested_GivesTheDebriefOffTheCaller()
    {
        _triggers.Requested(session: true);
        await _triggers.Giving;

        Assert.StartsWith("Session over:", Assert.IsType<TextSaying>(Assert.Single(_said)).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Cancel_EndsTheWaits()
    {
        _triggers.Balance(new ReadingValue(1_000, T0));
        _triggers.Balance(new ReadingValue(2_000, T0));
        _triggers.Took(new GameQuit(T0));

        _triggers.Cancel();

        Assert.Equal(0, _time.Pending);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public void Wanted_NeedsTheDebriefsOnAndNoMute(bool switchedOn, bool muted, bool wanted) =>
        Assert.Equal(wanted, DebriefTriggers.Wanted(switchedOn, muted));

    [Fact]
    public void DebriefedEnds_AreTheLeaveAndTheQuit() =>
        Assert.Equal(DebriefTriggers.DebriefedEnds, [SessionEnds.Left, SessionEnds.Quit]);

    [Theory]
    [InlineData(1, "1st")]
    [InlineData(2, "2nd")]
    [InlineData(3, "3rd")]
    [InlineData(4, "4th")]
    [InlineData(11, "11th")]
    [InlineData(21, "21st")]
    public void Ordinal_IsWrittenInDigits(int number, string ordinal) =>
        Assert.Equal(ordinal, DebriefTriggers.Ordinal(number));

    [Fact]
    public void Compare_WithFourRunsOrMore_GivesThePlaceAndTheMedian()
    {
        var records = new List<LedgerRecord> { new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 }, new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 } };
        var balance = 0L;
        foreach (var (start, profit) in new[] { (0, 10_000), (60, 30_000), (120, 20_000), (180, 40_000) })
        {
            records.Add(Balance(T0.AddMinutes(start), balance));
            balance += profit;
            records.Add(Balance(T0.AddMinutes(start + 60), balance));
        }

        var report = LedgerMeasures.Report(records, TimeZoneInfo.Utc);
        var comparison = LedgerDebriefs.Compare(report, report.Runs[^1]);

        Assert.NotNull(comparison);
        Assert.Equal((1, 4), (comparison.Place, comparison.Of));
        Assert.Equal(25_000, comparison.MedianRate, 0);
        // A run is compared with the runs up to its own end: the third has only three, so it has no comparison.
        Assert.Null(LedgerDebriefs.Compare(report, report.Runs[2]));
    }

    [Fact]
    public async Task RunClosed_SendsNoFieldBeyondTheAllowList()
    {
        // DATA-17: every field the allow-list does not name carries a marker, and the debrief's request holds none.
        var at = InFlight with { Armistice = "MARKERZONE" };
        IReadOnlyList<LedgerRecord> records =
        [
            new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0, Channel = "MARKERCHANNEL", Build = "MARKERBUILD" },
            new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
            new() { Kind = LedgerKinds.Contract, Time = T0, State = ContractStates.Tracked, Title = "MARKERTITLE", Issuer = "Crusader Security", Contract = "MARKERID", Session = T0 },
            new() { Kind = LedgerKinds.Balance, Time = T0, Value = 1_000, At = at, Session = T0 },
            new() { Kind = LedgerKinds.Balance, Time = T0.AddMinutes(36), Value = 13_437, At = at, Session = T0 },
            new() { Kind = LedgerKinds.Contract, Time = T0.AddMinutes(36), State = "completed", Title = "MARKERTITLE", Issuer = "Crusader Security", Contract = "MARKERID", Session = T0 },
        ];
        var llm = new FakeLlmClient();
        llm.Answer("Done.");
        var log = new AppLog(_logText, TimeProvider.System, profile: null);
        var time = new TimerTime();
        var keys = new FakeKeyStore { Keys = { ["anthropic"] = "sk-ant-api03-key000000000000" } };
        var debriefs = new Debriefs(new LlmSender(llm, keys, time, log), new ExchangeBudget(TimeProvider.System), s => _said.Add(s.Value!), time, log);
        using var triggers = new DebriefTriggers(_ => Task.FromResult(records), debriefs, TimeZoneInfo.Utc, time, action => action(), () => true, log);

        await triggers.RunClosedAsync(TestContext.Current.CancellationToken);

        var request = System.Text.Encoding.UTF8.GetString(MessagesClient.Write(Assert.Single(llm.Requests)).Span);
        Assert.Contains("Crusader Security", request, StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", request, StringComparison.Ordinal);
    }

    private static LedgerRecord Balance(DateTimeOffset time, long value) =>
        new() { Kind = LedgerKinds.Balance, Time = time, Value = value, At = InFlight, Session = T0 };
}
