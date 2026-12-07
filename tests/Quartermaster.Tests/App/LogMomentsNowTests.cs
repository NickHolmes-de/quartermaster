using Quartermaster.App;
using Quartermaster.Game.GameLog;
using Quartermaster.Ledger;

namespace Quartermaster.Tests.App;

/// <summary>
/// The log's moments held in memory for <c>player_now</c>: the crime stat raised and the last wound, each forgotten at a
/// session's end, and the wound at a death or a spawn.
/// </summary>
public sealed class LogMomentsNowTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly LogMomentsNow _moments = new();

    private void Line(GameLogKind kind, int minute) => _moments.Take(new MarkerLine(kind, T0.AddMinutes(minute)));

    [Fact]
    public void Now_NothingSeen_HoldsNoMoment()
    {
        Assert.Equal(default, _moments.Now);
    }

    [Fact]
    public void Take_EachMoment_HoldsItsLatestTime_AndTheLastWoundsWord()
    {
        Line(GameLogKind.CrimeStatRaised, 1);
        Line(GameLogKind.CrimeStatRaised, 3);
        Line(GameLogKind.Bleeding, 4);
        Assert.Equal(new HeldMoments(T0.AddMinutes(3), LogMomentsNow.Bleeding, T0.AddMinutes(4)), _moments.Now);

        Line(GameLogKind.Incapacitated, 6);
        Assert.Equal(new HeldMoments(T0.AddMinutes(3), LogMomentsNow.Downed, T0.AddMinutes(6)), _moments.Now);
    }

    [Fact]
    public void Take_AnyOtherLine_ChangesNothing()
    {
        Line(GameLogKind.Bleeding, 1);
        var held = _moments.Now;

        Line(GameLogKind.PlayerUnbound, 2);
        Line(GameLogKind.QuantumArrived, 3);
        _moments.Take(new ShipCalled(T0.AddMinutes(4)));

        Assert.Equal(held, _moments.Now);
    }

    [Theory]
    [InlineData(GameLogKind.PlayerDied)]
    [InlineData(GameLogKind.ClientSpawned)]
    internal void Take_ADeathOrASpawn_ForgetsTheWound_NotTheCrimeStat(GameLogKind kind)
    {
        Line(GameLogKind.CrimeStatRaised, 1);
        Line(GameLogKind.Incapacitated, 2);

        Line(kind, 3);

        Assert.Equal(new HeldMoments(T0.AddMinutes(1), null, null), _moments.Now);
    }

    [Fact]
    public void Take_ASessionsEndOrStart_ForgetsBoth()
    {
        GameEvent[] ends = [new GameStarted(T0, "LIVE", null), new GameStopped(), new ServerJoined(T0), new ServerLeft(T0), new GameQuit(T0)];
        foreach (var end in ends)
        {
            Line(GameLogKind.CrimeStatRaised, 1);
            Line(GameLogKind.Bleeding, 2);

            _moments.Take(end);

            Assert.Equal(default, _moments.Now);
        }
    }
}
