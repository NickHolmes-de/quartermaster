using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

/// <summary>
/// A made-up ledger of a few thousand records, so that the derivations are run at a size where a nested scan would
/// show (docs/ledger-measures.md "Recomputing"). There is no timing assertion, so that the test is not flaky: it checks that
/// a ledger of many sessions gives each session the figures one session gives.
/// </summary>
public class LedgerScaleTests
{
    private const string Ship = "AEGS_Example";

    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly LedgerContext InFlight = new() { Seat = "SEATED", Role = "PILOT", Ship = Ship, Landed = false };
    private static readonly LedgerContext OnThePad = new() { Seat = "SEATED", Role = "PILOT", Ship = Ship, Landed = true, Armistice = "inside" };
    private static readonly LedgerContext OnFoot = new() { Seat = "ON_FOOT" };

    /// <summary>What one session earns and spends, in aUEC, so that the next starts where it ended.</summary>
    private const long PerSession = -1_000 + 10_000 + 30_000 - 600 - 5_000 + 8_000 - 400 - 100;

    /// <summary>
    /// The labels that make on-foot debits and credits trade, then <paramref name="count"/> sessions a day apart. Each
    /// has two contracts at once, with a running cost they share; a trade run, with a running cost while it is at work;
    /// a running cost at the stop after its work, and one after the ship has left that stop.
    /// </summary>
    private static List<LedgerRecord> Ledger(int count)
    {
        var records = new List<LedgerRecord>
        {
            Label(credit: false, RunParts.Cost),
            Label(credit: true, RunParts.Earning),
        };
        for (var index = 0; index < count; index++)
        {
            var start = T0.AddDays(index);
            var balance = 100_000 + (PerSession * index);
            LedgerRecord Balance(int minutes, long change, LedgerContext at)
            {
                balance += change;
                return new() { Kind = LedgerKinds.Balance, Time = start.AddMinutes(minutes), Session = start, Value = balance, At = at };
            }

            LedgerRecord Mark(int minutes, string state, string title) =>
                new() { Kind = LedgerKinds.Contract, Time = start.AddMinutes(minutes), Session = start, State = state, Title = $"{title} {index}", Issuer = "Guild A" };

            LedgerRecord Landing(int minutes, LedgerContext at) =>
                new() { Kind = LedgerKinds.Landing, Time = start.AddMinutes(minutes), Session = start, At = at };

            records.AddRange(
            [
                new() { Kind = LedgerKinds.SessionStart, Time = start, Session = start },
                new() { Kind = LedgerKinds.SessionInGame, Time = start, Session = start },
                Mark(0, ContractStates.Tracked, "First"),
                Mark(0, ContractStates.Tracked, "Second"),
                Balance(1, 0, OnFoot),
                Landing(5, InFlight),
                Balance(10, -1_000, OnThePad),
                Mark(30, ContractStates.Completed, "First"),
                Balance(30, 10_000, OnFoot),
                Mark(60, ContractStates.Completed, "Second"),
                Balance(60, 30_000, OnFoot),
                Landing(65, OnThePad),
                Balance(66, -600, OnThePad),
                Balance(70, -5_000, OnFoot),
                Balance(80, 8_000, OnFoot),
                Landing(82, InFlight),
                Landing(85, OnThePad),
                Balance(86, -400, OnThePad),
                Landing(87, InFlight),
                Balance(88, -100, OnThePad),
                new() { Kind = LedgerKinds.SessionEnd, Time = start.AddMinutes(90), Session = start, How = SessionEnds.Left },
            ]);
        }

        return records;
    }

    private static LedgerRecord Label(bool credit, string part) => new()
    {
        Kind = LedgerKinds.Label,
        Time = T0.AddMinutes(-1),
        For = LabelFor.Kind,
        Match = new LedgerMatch { Credit = credit, Seat = "ON_FOOT" },
        Place = LabelPlaces.Run,
        Activity = Activities.Trade,
        Part = part,
    };

    private static (string Activity, string? Ship, double Hours, long Profit, long RunningCosts) Figure(RunFigure run) =>
        (run.Run.Activity.Name, run.Ship, Math.Round(run.Hours, 9), run.Profit, run.RunningCosts);

    [Fact]
    public void Report_OneSession_GivesTheFiguresWorkedOutByHand()
    {
        var report = LedgerMeasures.Report(Ledger(1), TimeZoneInfo.Utc);

        // The 1,000 at ten minutes is shared by both contracts; the 600 falls in the trade's work, from the second
        // contract's end at 60 minutes to its sale at 80; the 400 is at the stop after it; the 100 after the ship left.
        Assert.Equal(
            [
                (Activities.Contract, Ship, 0.25, 10_000L - 500, 500L),
                (Activities.Contract, Ship, 0.75, 30_000L - 500, 500L),
                (Activities.Trade, (string?)null, Math.Round(20 / 60d, 9), 8_000L - 5_000 - 600 - 400, 1_000L),
            ],
            report.Runs.Select(Figure));
        Assert.Equal(100, report.RunningCostsOutsideRuns);
        Assert.Equal(0, report.Unplaced);
    }

    [Fact]
    public void Report_ThreeHundredSessions_GivesEachTheFiguresOfOne()
    {
        const int Sessions = 300;
        var one = LedgerMeasures.Report(Ledger(1), TimeZoneInfo.Utc);
        var records = Ledger(Sessions);

        var report = LedgerMeasures.Report(records, TimeZoneInfo.Utc);

        Assert.True(records.Count > 6_000);
        Assert.Equal(Enumerable.Repeat(one.Runs.Select(Figure), Sessions).SelectMany(runs => runs), report.Runs.Select(Figure));
        Assert.Equal(one.RunningCostsOutsideRuns * Sessions, report.RunningCostsOutsideRuns);
        Assert.Equal(
            one.Periods[0].ByActivity.Select(group => (group.Name, group.Runs * Sessions, group.Profit * Sessions)),
            report.Periods[0].ByActivity.Select(group => (group.Name, group.Runs, group.Profit)));
        var ship = Assert.Single(report.CostPeriods[0].Ships);
        Assert.Equal(Assert.Single(one.CostPeriods[0].Ships).Total * Sessions, ship.Total);
        Assert.Equal(ship.Total, ship.AgainstRuns + ship.OutsideRuns);
        Assert.Empty(report.OpenRuns);
    }
}
