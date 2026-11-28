using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

/// <summary>The records are made up, in the shapes of docs/ledger.md.</summary>
public sealed class LedgerSessionsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 45, TimeSpan.Zero);

    private static DateTimeOffset At(int seconds) => T0.AddSeconds(seconds);

    private static LedgerRecord Rec(string kind, int seconds, DateTimeOffset? session = null, string? how = null, string? state = null) =>
        LedgerFileTests.Record(kind, At(seconds), session, how, state);

    [Fact]
    public void Derive_AWholeSession_RunsFromItsJoinToItsEnd()
    {
        var s = At(0);

        var sessions = LedgerSessions.Derive(
        [
            Rec(LedgerKinds.GameStart, -30),
            Rec(LedgerKinds.SessionStart, 0, s),
            Rec(LedgerKinds.SessionInGame, 20, s),
            Rec(LedgerKinds.SessionEnd, 600, s, how: SessionEnds.Left),
            Rec(LedgerKinds.GameStop, 610),
        ]);

        var session = Assert.Single(sessions);
        Assert.Equal(s, session.Start);
        Assert.Equal(At(20), session.InGame);
        Assert.Equal(At(600), session.End);
        Assert.Equal(SessionEnds.Left, session.How);
        Assert.False(session.IsCutShort);
        Assert.Empty(session.Gaps);
        Assert.Equal("LIVE 4.10.0.1", session.Game);
    }

    [Fact]
    public void Derive_ARepeatedStart_IsTheSameSession()
    {
        var s = At(0);

        var session = Assert.Single(LedgerSessions.Derive(
        [
            Rec(LedgerKinds.SessionStart, 0, s),
            Rec(LedgerKinds.SessionInGame, 20, s),
            Rec(LedgerKinds.SessionStart, 0, s),
            Rec(LedgerKinds.SessionInGame, 20, s),
            Rec(LedgerKinds.SessionEnd, 600, s, how: SessionEnds.Left),
        ]));

        Assert.Equal(At(20), session.InGame);
        Assert.Equal(SessionEnds.Left, session.How);
    }

    [Fact]
    public void Derive_ASessionWithNoEnd_IsCutShortAtItsLastRecord()
    {
        var s = At(0);

        var session = Assert.Single(LedgerSessions.Derive(
        [
            Rec(LedgerKinds.SessionStart, 0, s),
            Rec(LedgerKinds.SessionInGame, 20, s),
            Rec(LedgerKinds.Balance, 90, s),
        ]));

        Assert.True(session.IsCutShort);
        Assert.Null(session.How);
        Assert.Equal(At(90), session.End);
    }

    [Fact]
    public void Derive_ASessionThatAnotherFollows_IsCutShort()
    {
        var sessions = LedgerSessions.Derive(
        [
            Rec(LedgerKinds.SessionStart, 0, At(0)),
            Rec(LedgerKinds.SessionInGame, 20, At(0)),
            Rec(LedgerKinds.SessionStart, 300, At(300)),
            Rec(LedgerKinds.SessionEnd, 400, At(300), how: SessionEnds.Quit),
        ]);

        Assert.Equal(2, sessions.Count);
        Assert.True(sessions[0].IsCutShort);
        Assert.Equal(At(20), sessions[0].End);
        Assert.Equal(SessionEnds.Quit, sessions[1].How);
    }

    [Fact]
    public void Derive_TheAppStoppedAndStartedAgain_MarksTheSpanUnwatched()
    {
        var s = At(0);

        var session = Assert.Single(LedgerSessions.Derive(
        [
            Rec(LedgerKinds.SessionStart, 0, s),
            Rec(LedgerKinds.AppStop, 100, s),
            Rec(LedgerKinds.AppStart, 160),
            Rec(LedgerKinds.SessionEnd, 200, s, how: SessionEnds.Left),
        ]));

        Assert.Equal([new Unwatched(At(100), At(160))], session.Gaps);
        Assert.Equal(At(200), session.End);
    }

    [Fact]
    public void Derive_TheAppCrashed_MarksTheSpanFromItsLastRecord()
    {
        var s = At(0);

        var session = Assert.Single(LedgerSessions.Derive(
        [
            Rec(LedgerKinds.SessionStart, 0, s),
            Rec(LedgerKinds.SessionInGame, 20, s),
            Rec(LedgerKinds.AppStart, 500),
            Rec(LedgerKinds.SessionEnd, 520, s, how: SessionEnds.Left),
        ]));

        Assert.Equal([new Unwatched(At(20), At(500))], session.Gaps);
    }

    [Fact]
    public void Derive_TheTelemetryWentDownAndUp_MarksTheSpanUnwatched()
    {
        var s = At(0);

        var session = Assert.Single(LedgerSessions.Derive(
        [
            Rec(LedgerKinds.SessionStart, 0, s),
            Rec(LedgerKinds.Telemetry, 50, state: "up"),
            Rec(LedgerKinds.Telemetry, 100, state: "down"),
            Rec(LedgerKinds.Telemetry, 130, state: "up"),
        ]));

        Assert.Equal([new Unwatched(At(100), At(130))], session.Gaps);
    }

    [Fact]
    public void Derive_NoSessions_IsEmpty() =>
        Assert.Empty(LedgerSessions.Derive([Rec(LedgerKinds.GameStart, 0), Rec(LedgerKinds.GameStop, 10)]));
}
