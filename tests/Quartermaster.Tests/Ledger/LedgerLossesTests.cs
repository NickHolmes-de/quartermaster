using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

/// <summary>What a loss cost, and the claim's ship (docs/ledger-measures.md "What a Loss Cost", docs/ledger-runs.md "The Claim's Debit").</summary>
public class LedgerLossesTests
{
    private const string Definition = "BountyHunter_KillShip_Hard";

    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly LedgerContext OnFoot = new() { Seat = "ON_FOOT" };

    private static DateTimeOffset At(int minutes, int seconds = 0) => T0.AddMinutes(minutes).AddSeconds(seconds);

    /// <summary>A session in the universe from <see cref="T0"/>, with a first balance.</summary>
    private static List<LedgerRecord> Start(long balance = 100_000) =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 },
        new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
        Balance(T0, balance),
    ];

    private static LedgerRecord Balance(DateTimeOffset time, long value) =>
        new() { Kind = LedgerKinds.Balance, Time = time, Value = value, At = OnFoot, Session = T0 };

    private static LedgerRecord Lost(DateTimeOffset time, string? ship = "AEGS_Gladius") =>
        new() { Kind = LedgerKinds.ShipLost, Time = time, ShipClass = ship, Reason = "Combat", Session = T0 };

    private static LedgerRecord Claim(DateTimeOffset time) => new() { Kind = LedgerKinds.Claim, Time = time, Session = T0 };

    private static LedgerRecord Contract(DateTimeOffset time, string state, string id, string? definition = Definition) =>
        new() { Kind = LedgerKinds.Contract, Time = time, State = state, Contract = id, Definition = definition, Session = T0 };

    private static MoneyReport Report(List<LedgerRecord> records) =>
        LedgerMeasures.Report([.. records.OrderBy(record => record.Time)], TimeZoneInfo.Utc);

    /// <summary>Three paid runs of <see cref="Definition"/>, paying 10,000, 30,000 and 20,000 aUEC, so that it usually pays 20,000.</summary>
    private static List<LedgerRecord> ThreePaidRuns()
    {
        var records = Start(0);
        long balance = 0;
        foreach (var (minute, reward, id) in new[] { (10, 10_000L, "a"), (20, 30_000L, "b"), (30, 20_000L, "c") })
        {
            records.Add(Contract(At(minute - 5), ContractStates.Taken, id));
            records.Add(Contract(At(minute), ContractStates.Completed, id));
            balance += reward;
            records.Add(Balance(At(minute, 1), balance));
        }

        return records;
    }

    [Fact]
    public void Report_AClaim_IsTheLosssFeeAndAClaimRunningCostOfItsShip()
    {
        var records = Start();
        records.Add(Lost(At(10)));
        records.Add(Claim(At(12)));
        records.Add(Balance(At(12, 5), 98_000));

        var report = Report(records);

        var loss = Assert.Single(report.Losses);
        Assert.Equal(("AEGS_Gladius", "Combat", 2_000L, 2_000L, true), (loss.Ship, loss.Reason, loss.ClaimFee, loss.Cost, loss.IsWhole));
        Assert.Empty(loss.Failed);
        var cost = Assert.Single(report.RunningCostFigures);
        Assert.Equal((RunningCostKind.Claim, "AEGS_Gladius", 2_000L), (cost.Kind, cost.Ship, cost.Amount));
        var ship = Assert.Single(report.LossPeriods[0].Ships);
        Assert.Equal(("AEGS_Gladius", 1, 1, 2_000L, 0, 2_000L, true), (ship.Ship, ship.Losses, ship.Claims, ship.ClaimFees, ship.ContractsFailed, ship.Cost, ship.IsWhole));
    }

    [Fact]
    public void Report_AShipLostWithNoClaim_HasNoFeeAndNoWholeCost()
    {
        var records = Start();
        records.Add(Lost(At(10)));

        var loss = Assert.Single(Report(records).Losses);

        Assert.Equal((null, 0L, false), (loss.ClaimFee, loss.Cost, loss.IsWhole));
    }

    [Fact]
    public void Report_AContractFailedWithTheLoss_AddsWhatItsDefinitionUsuallyPays()
    {
        var records = ThreePaidRuns();
        records.Add(Contract(At(40), ContractStates.Taken, "d"));
        records.Add(Lost(At(50)));
        records.Add(Contract(At(50, 30), ContractStates.Failed, "d"));
        records.Add(Claim(At(52)));
        records.Add(Balance(At(52, 5), 59_000));

        var loss = Assert.Single(Report(records).Losses);

        var failed = Assert.Single(loss.Failed);
        Assert.Equal((Definition, "hard", 20_000L), (failed.Definition, failed.Difficulty, failed.UsualEarning));
        Assert.Equal("BountyHunter", failed.Faction);
        Assert.Equal((1_000L, 21_000L, true), (loss.ClaimFee, loss.Cost, loss.IsWhole));
    }

    [Fact]
    public void Report_AFailedRecordWithNoDefinition_TakesItsTakingsDefinition()
    {
        var records = ThreePaidRuns();
        records.Add(Contract(At(40), ContractStates.Taken, "d"));
        records.Add(Lost(At(50)));
        records.Add(Contract(At(50, 30), ContractStates.Failed, "d", definition: null));

        var failed = Assert.Single(Assert.Single(Report(records).Losses).Failed);

        Assert.Equal((Definition, 20_000L), (failed.Definition, failed.UsualEarning));
    }

    [Fact]
    public void Report_AClaimsDebitALabelPlacesElsewhere_IsNoFee()
    {
        var records = Start();
        records.Add(Lost(At(10)));
        records.Add(Claim(At(12)));
        records.Add(Balance(At(12, 5), 98_000));
        records.Add(new() { Kind = LedgerKinds.Label, Time = At(20), For = LabelFor.Entry, Entry = At(12, 5), Amount = -2_000, Place = LabelPlaces.Apart });

        var report = Report(records);

        Assert.Null(Assert.Single(report.Losses).ClaimFee);
        Assert.Empty(report.RunningCostFigures);
    }

    [Fact]
    public void Report_AnOpenRunOfAnEarlierSession_IsNotAtWorkAtALoss()
    {
        var earlier = T0.AddDays(-1);
        var records = Start();
        records.Add(new() { Kind = LedgerKinds.SessionStart, Time = earlier, Session = earlier });
        records.Add(new() { Kind = LedgerKinds.Balance, Time = earlier, Value = 101_000, At = OnFoot, Session = earlier });
        records.Add(new() { Kind = LedgerKinds.Balance, Time = earlier.AddMinutes(1), Value = 100_000, At = OnFoot, Session = earlier });
        records.Add(new() { Kind = LedgerKinds.Label, Time = earlier.AddMinutes(2), For = LabelFor.Entry, Entry = earlier.AddMinutes(1), Amount = -1_000, Place = LabelPlaces.Run, Activity = Activities.Trade, Part = RunParts.Cost });
        records.Add(Lost(At(10)));

        var report = Report(records);

        Assert.Single(report.OpenRuns);
        Assert.Empty(Assert.Single(report.Losses).RunsAtWork);
    }

    [Theory]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public void Report_AFailureOnlyWithinTheWindow_FailedWithTheLoss(int seconds, bool counted)
    {
        var records = Start();
        records.Add(Lost(At(10)));
        records.Add(Contract(At(10, seconds), ContractStates.Failed, "d"));

        Assert.Equal(counted ? 1 : 0, Assert.Single(Report(records).Losses).Failed.Count);
    }

    [Fact]
    public void Report_AFailedContractWhoseDefinitionHasFewerThanThreePaidRuns_IsAPartNotKnown()
    {
        var records = Start();
        records.Add(Lost(At(10)));
        records.Add(Contract(At(10, 5), ContractStates.Failed, "d"));
        records.Add(Claim(At(12)));
        records.Add(Balance(At(12, 5), 98_000));

        var loss = Assert.Single(Report(records).Losses);

        Assert.Null(Assert.Single(loss.Failed).UsualEarning);
        Assert.Equal((2_000L, false), (loss.Cost, loss.IsWhole));
    }

    [Fact]
    public void Report_AFailureAfterTwoLosses_FailedWithTheLaterOnly()
    {
        var records = Start();
        records.Add(Lost(At(10), "first"));
        records.Add(Lost(At(10, 20), "second"));
        records.Add(Contract(At(10, 30), ContractStates.Failed, "d"));

        Assert.Equal([0, 1], Report(records).Losses.Select(loss => loss.Failed.Count));
    }

    [Fact]
    public void Report_ALossFallsInTheMonthOfItsTime()
    {
        var records = Start();
        records.Add(Lost(At(10)));

        Assert.Equal([LedgerMeasures.AllTime, "2026-01"], Report(records).LossPeriods.Select(period => period.Period));
    }

    [Fact]
    public void Claims_EachClaimTakesTheLastUnclaimedLossOfItsSession()
    {
        var records = Start();
        records.Add(Lost(At(10), "first"));
        records.Add(Lost(At(11), "second"));
        records.Add(Claim(At(12)));
        records.Add(Claim(At(13)));
        records.Add(Claim(At(14)));

        var claims = LedgerLosses.Claims([.. records.OrderBy(record => record.Time)]);

        Assert.Equal(["second", "first", null], claims.Select(pair => pair.Loss?.ShipClass));
    }

    [Fact]
    public void Claims_ALossOfAnotherSession_IsNotTaken()
    {
        var other = At(5);
        var records = Start();
        records.Add(Lost(At(10)) with { Session = other });
        records.Add(Claim(At(12)));

        Assert.Null(Assert.Single(LedgerLosses.Claims([.. records.OrderBy(record => record.Time)])).Loss);
    }

    [Fact]
    public void Report_AClaimForNoLoss_IsAClaimRunningCostOfNoShip()
    {
        var records = Start();
        records.Add(Claim(At(12)));
        records.Add(Balance(At(12, 5), 98_000));

        var cost = Assert.Single(Report(records).RunningCostFigures);

        Assert.Equal((RunningCostKind.Claim, LedgerMeasures.NoShip), (cost.Kind, cost.Ship));
    }

    [Fact]
    public void FromName_Claim_IsUnknown_SinceOnlyTheRulesGiveIt() =>
        Assert.Same(RunningCostKind.Unknown, RunningCostKind.FromName(RunningCosts.Claim));
}
