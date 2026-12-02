using Quartermaster.GameState;
using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

/// <summary>The records are made up, and each figure is worked out by hand in the test.</summary>
public class LedgerLegsTests
{
    private const string Ship = "AEGS_Example";
    private const string Station = "Example Station";
    private const string Outpost = "Example Outpost";
    private const string Site = "Example Site";

    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset At(double minutes) => T0.AddMinutes(minutes);

    private static LedgerContext Context(bool landed, double? hydrogen, string? destination = null, string ship = Ship, string role = "PILOT", bool power = true) =>
        new() { Seat = "SEATED", Role = role, Ship = ship, Landed = landed, Power = power, Hydrogen = hydrogen, Destination = destination };

    private static LedgerRecord Record(string kind, double minutes, LedgerContext? at = null, string? state = null, string game = "LIVE 4.10.0.1", DateTimeOffset? session = null) =>
        new() { Kind = kind, Time = At(minutes), Game = game, Session = session ?? T0, At = at, State = state };

    private static LedgerRecord Start(DateTimeOffset? session = null) =>
        new() { Kind = LedgerKinds.SessionStart, Time = session ?? T0, Session = session ?? T0 };

    private static LedgerRecord Arrived(double minutes, string destination, double? hydrogen = null, string game = "LIVE 4.10.0.1") =>
        Record(LedgerKinds.Quantum, minutes, Context(landed: false, hydrogen, destination), QuantumStates.Arrived, game);

    private static LedgerRecord Targeted(double minutes, string destination, double? hydrogen = null) =>
        Record(LedgerKinds.Quantum, minutes, Context(landed: false, hydrogen, destination), QuantumStates.Targeted);

    private static LedgerRecord Landed(double minutes, double? hydrogen, string ship = Ship, string role = "PILOT", bool power = true) =>
        Record(LedgerKinds.Landing, minutes, Context(landed: true, hydrogen, ship: ship, role: role, power: power));

    private static LedgerRecord Departed(double minutes, double? hydrogen, string game = "LIVE 4.10.0.1", string role = "PILOT") =>
        Record(LedgerKinds.Landing, minutes, Context(landed: false, hydrogen, role: role), game: game);

    /// <summary>A leg from the station to the outpost, starting at <paramref name="start"/> minutes, using <paramref name="used"/> of the tank.</summary>
    private static List<LedgerRecord> StationToOutpost(double start, double used, string game = "LIVE 4.10.0.1", string outpost = Outpost) =>
    [
        Arrived(start, Station, game: game),
        Landed(start + 1, 0.9),
        Departed(start + 10, 0.9, game),
        Targeted(start + 11, outpost),
        Arrived(start + 12, outpost),
        Landed(start + 15, 0.9 - used),
    ];

    [Fact]
    public void Derive_ALandedLeg_UsesTheFuelBetweenItsDepartureAndItsArrival()
    {
        var leg = Assert.Single(LedgerLegs.Derive([Start(), .. StationToOutpost(0, 0.15)]));

        Assert.Null(leg.Spoiled);
        Assert.Equal((Ship, Station, Outpost), (leg.Ship, leg.Departure.Name, leg.Arrival!.Name));
        Assert.Equal((At(10), At(15)), (leg.Departure.Time, leg.Arrival.Time));

        // 0.90 at the departure less 0.75 at the arrival.
        Assert.Equal(0.15, leg.Hydrogen!.Value, 9);
        Assert.Null(leg.Quantum);
        Assert.Equal("4.10", leg.Version);
    }

    [Fact]
    public void Derive_AStopInSpace_EndsOneLegAndStartsTheNextAndItsFuelCountsInNeither()
    {
        var legs = LedgerLegs.Derive(
        [
            Start(),
            Arrived(0, Station),
            Landed(1, 0.9),
            Departed(10, 0.9),
            Targeted(11, Site),
            Arrived(15, Site, hydrogen: 0.8),

            // A fight at the site uses 0.3 of the tank before the target for the way back, 20 minutes on.
            Targeted(35, Station, hydrogen: 0.5),
            Arrived(40, Station),
            Landed(42, 0.45),
        ]);

        Assert.Equal(2, legs.Count);
        Assert.Equal((Station, Site), (legs[0].Departure.Name, legs[0].Arrival!.Name));
        Assert.Equal(0.1, legs[0].Hydrogen!.Value, 9);
        Assert.Equal((Site, Station), (legs[1].Departure.Name, legs[1].Arrival!.Name));
        Assert.Equal(At(35), legs[1].Departure.Time);
        Assert.Equal(0.05, legs[1].Hydrogen!.Value, 9);
        Assert.All(legs, leg => Assert.Null(leg.Spoiled));
    }

    [Fact]
    public void Derive_AnArrivalLeftByANewTargetWithinTwoMinutes_IsAWaypointAndTheLegGoesOnThroughIt()
    {
        var leg = Assert.Single(LedgerLegs.Derive(
        [
            Start(),
            Arrived(0, Station),
            Landed(1, 0.9),
            Departed(10, 0.9),
            Targeted(11, Outpost),
            Arrived(12, Outpost),
            Targeted(13.5, Outpost),
            Arrived(14, Outpost),
            Landed(16, 0.7),
        ]));

        Assert.Equal((Station, Outpost), (leg.Departure.Name, leg.Arrival!.Name));
        Assert.Equal(0.2, leg.Hydrogen!.Value, 9);
    }

    [Fact]
    public void Derive_ARefillOnTheWay_SpoilsTheLeg()
    {
        var withRecord = LedgerLegs.Derive(
        [
            Start(),
            .. StationToOutpost(0, 0.15)[..4],
            new() { Kind = LedgerKinds.Fuel, Time = At(11.5), Session = T0, At = Context(landed: false, 0.95), Why = FuelReasons.Refill },
            Arrived(12, Outpost),
            Landed(15, 0.85),
        ]);
        var higher = LedgerLegs.Derive([Start(), .. StationToOutpost(0, -0.05)]);

        Assert.Equal(LegSpoiler.RefilledOnTheWay, Assert.Single(withRecord).Spoiled);
        Assert.Equal(LegSpoiler.RefilledOnTheWay, Assert.Single(higher).Spoiled);
    }

    [Theory]
    [InlineData(LedgerKinds.SessionEnd)]
    [InlineData(LedgerKinds.GameStop)]
    [InlineData(LedgerKinds.AppStop)]
    [InlineData(LedgerKinds.AppStart)]
    [InlineData(LedgerKinds.ShipCalled)]
    public void Derive_ALegEndedWithoutAnArrival_IsCutShortWithItsDepartureOnly(string kind)
    {
        var leg = Assert.Single(LedgerLegs.Derive([Start(), .. StationToOutpost(0, 0.15)[..4], Record(kind, 13)]));

        Assert.Equal(LegSpoiler.CutShort, leg.Spoiled);
        Assert.Null(leg.Arrival);
        Assert.Equal(Station, leg.Departure.Name);
    }

    [Fact]
    public void Derive_TheStreamDownWithinTheLeg_SpoilsItAsNotWatched()
    {
        var leg = Assert.Single(LedgerLegs.Derive(
        [
            Start(),
            .. StationToOutpost(0, 0.15)[..4],
            Record(LedgerKinds.Telemetry, 11.5, state: TelemetryStates.Down),
            Record(LedgerKinds.Telemetry, 11.8, state: TelemetryStates.Up),
            Arrived(12, Outpost),
            Landed(15, 0.75),
        ]));

        Assert.Equal(LegSpoiler.NotWatched, leg.Spoiled);
    }

    [Fact]
    public void Derive_AnotherShipAtTheArrival_SpoilsTheLegAsShipChanged()
    {
        var leg = Assert.Single(LedgerLegs.Derive([Start(), .. StationToOutpost(0, 0.15)[..5], Landed(15, 0.75, ship: "ANVL_Other")]));

        Assert.Equal(LegSpoiler.ShipChanged, leg.Spoiled);
    }

    [Fact]
    public void Derive_ALegFlownAsCrew_IsSpoiled()
    {
        var leg = Assert.Single(LedgerLegs.Derive([Start(), .. StationToOutpost(0, 0.15)[..5], Landed(15, 0.75, role: "COPILOT")]));

        Assert.Equal(LegSpoiler.AsCrew, leg.Spoiled);
    }

    [Fact]
    public void Derive_TheFirstDepartureOfASession_HasNoNameAndIsUnnamed()
    {
        var leg = Assert.Single(LedgerLegs.Derive([Start(), Departed(1, 0.9), Targeted(2, Station), Arrived(3, Station), Landed(5, 0.8)]));

        Assert.Equal(LegSpoiler.Unnamed, leg.Spoiled);
        Assert.Null(leg.Departure.Name);
        Assert.Equal(Station, leg.Arrival!.Name);
        Assert.Equal(0.1, leg.Hydrogen!.Value, 9);
    }

    /// <summary>A target set with the route line's start in its context.</summary>
    private static LedgerRecord TargetedFrom(double minutes, string destination, string start) =>
        Record(LedgerKinds.Quantum, minutes, Context(landed: false, null, destination) with { Start = start }, QuantumStates.Targeted);

    private const string City = "Example City";

    /// <summary>The store's rule, made up: only the city names a stop.</summary>
    private static bool CityOnly(string start, string? target) => start == City;

    [Theory]
    [InlineData(0.5)]
    [InlineData(2)]
    public void Derive_TheFirstDepartureOfASession_IsNamedByTheStartOfATargetSetOnThePadOrAfterTakeOff(double targetAt)
    {
        List<LedgerRecord> records = [Start(), Departed(1, 0.9), TargetedFrom(targetAt, Station, City), Arrived(3, Station), Landed(5, 0.8)];

        var leg = Assert.Single(LedgerLegs.Derive([.. records.OrderBy(r => r.Time)], CityOnly));

        Assert.Null(leg.Spoiled);
        Assert.Equal((City, Station), (leg.Departure.Name, leg.Arrival!.Name));
    }

    [Fact]
    public void Derive_AStartThatNamesNoStop_OrNoStore_LeavesTheStopUnnamed()
    {
        List<LedgerRecord> fromPlanet = [Start(), Departed(1, 0.9), TargetedFrom(2, Station, "Example Planet"), Arrived(3, Station), Landed(5, 0.8)];
        List<LedgerRecord> fromCity = [Start(), Departed(1, 0.9), TargetedFrom(2, Station, City), Arrived(3, Station), Landed(5, 0.8)];

        Assert.Equal(LegSpoiler.Unnamed, Assert.Single(LedgerLegs.Derive(fromPlanet, CityOnly)).Spoiled);
        Assert.Equal(LegSpoiler.Unnamed, Assert.Single(LedgerLegs.Derive(fromCity)).Spoiled);
    }

    [Fact]
    public void Derive_OnlyTheFirstTargetFromAStop_NamesIt()
    {
        var legs = LedgerLegs.Derive(
            [Start(), Departed(1, 0.9), TargetedFrom(2, Outpost, "Example Planet"), TargetedFrom(3, Station, City), Arrived(4, Station), Landed(6, 0.8)],
            CityOnly);

        Assert.Null(Assert.Single(legs).Departure.Name);
    }

    [Fact]
    public void Derive_AStopAJumpNamed_KeepsThatName()
    {
        var legs = LedgerLegs.Derive(
            [Start(), .. StationToOutpost(0, 0.15), Departed(20, 0.75), TargetedFrom(21, Station, City), Arrived(22, Station), Landed(25, 0.7)],
            CityOnly);

        Assert.Equal([(Station, Outpost), (Outpost, Station)], legs.Select(leg => (leg.Departure.Name, leg.Arrival!.Name)));
    }

    [Fact]
    public void Derive_ALandingInNormalFlightBeforeAnyJump_IsNamedByTheNextTargetsStart()
    {
        var legs = LedgerLegs.Derive(
            [Start(), Departed(1, 0.9), Landed(5, 0.85), Departed(10, 0.85), TargetedFrom(11, Station, City), Arrived(12, Station), Landed(15, 0.7)],
            CityOnly);

        Assert.Equal(2, legs.Count);
        Assert.Equal(City, legs[0].Arrival!.Name);
        Assert.Equal(LegSpoiler.Unnamed, legs[0].Spoiled);
        Assert.Null(legs[1].Spoiled);
        Assert.Equal((City, Station), (legs[1].Departure.Name, legs[1].Arrival!.Name));
    }

    [Fact]
    public void Derive_ANewSession_StartsAStopOnlyItsOwnTargetsName()
    {
        var second = T0.AddHours(1);
        var legs = LedgerLegs.Derive(
        [
            Start(), TargetedFrom(1, Station, City),
            Start(second),
            Record(LedgerKinds.Landing, 61, Context(landed: false, 0.9), session: second),
            Record(LedgerKinds.Quantum, 62, Context(landed: false, null, Station), QuantumStates.Arrived, session: second),
            Record(LedgerKinds.Landing, 64, Context(landed: true, 0.8), session: second),
        ], CityOnly);

        Assert.Null(Assert.Single(legs).Departure.Name);
    }

    [Fact]
    public void Derive_AChangeUnderTwoHundredthsOfTheTank_IsNoiseAndCountsAs0()
    {
        var leg = Assert.Single(LedgerLegs.Derive([Start(), .. StationToOutpost(0, 0.015)]));

        Assert.Equal(0, leg.Hydrogen);
        Assert.Null(leg.Spoiled);
    }

    [Fact]
    public void Derive_A0WithThePowerOff_IsNoReadingSoTheLegHasNoHydrogenFigure()
    {
        var leg = Assert.Single(LedgerLegs.Derive([Start(), .. StationToOutpost(0, 0.15)[..5], Landed(15, 0, power: false)]));

        Assert.Null(leg.Arrival!.Hydrogen);
        Assert.Null(leg.Hydrogen);
    }

    [Fact]
    public void Derive_AnArrivalInSpaceAtTheEndOfTheRecords_IsAStopOnlyOnceTheShipHasStayedTwoMinutes()
    {
        List<LedgerRecord> flying = [Start(), .. StationToOutpost(0, 0.15)[..4], Arrived(12, Site, hydrogen: 0.8)];

        Assert.Empty(LedgerLegs.Derive([.. flying, Record(LedgerKinds.Seat, 13, Context(landed: false, 0.8))]));
        var leg = Assert.Single(LedgerLegs.Derive([.. flying, Record(LedgerKinds.Seat, 14, Context(landed: false, 0.8))]));
        Assert.Equal((Site, 0.1), (leg.Arrival!.Name, Math.Round(leg.Hydrogen!.Value, 9)));
        Assert.Null(leg.Spoiled);
    }

    [Fact]
    public void Derive_TheRecordsOutOfTimeOrder_AreTakenByTheirTimes()
    {
        var records = StationToOutpost(0, 0.15);
        (records[4], records[5]) = (records[5], records[4]);

        var leg = Assert.Single(LedgerLegs.Derive([Start(), .. records]));

        Assert.Equal(0.15, leg.Hydrogen!.Value, 9);
    }

    [Fact]
    public void Report_FourLegsOfARouteWithItsReturn_GivesTheSpreadAndListsTheReturnBesideIt()
    {
        var report = LedgerLegs.Report(
        [
            Start(),
            .. StationToOutpost(0, 0.10),
            .. StationToOutpost(100, 0.20),
            .. StationToOutpost(200, 0.30, "LIVE 4.9.2.0"),
            .. StationToOutpost(300, 0.40),

            // The return: from the outpost, named by the last jump, back to the station.
            Departed(320, 0.5),
            Targeted(321, Station),
            Arrived(322, Station),
            Landed(325, 0.45),
        ]);

        Assert.Equal(2, report.Routes.Count);
        var route = report.Routes[0];
        Assert.Equal((Ship, Outpost, Station, 1), (route.Ship, route.From, route.To, route.Legs));
        Assert.Equal([0.05], [.. Assert.Single(route.Kinds).Used.Select(used => Math.Round(used, 9))]);

        route = report.Routes[1];
        Assert.Equal((Station, Outpost, 4), (route.From, route.To, route.Legs));
        var hydrogen = Assert.Single(route.Kinds);
        Assert.Equal(FuelKind.Hydrogen, hydrogen.Kind);

        // Sorted 0.10, 0.20, 0.30, 0.40: the median between 0.20 and 0.30, the quartiles a quarter of the way from the ends.
        Assert.Equal(0.25, hydrogen.Spread!.Median, 9);
        Assert.Equal(0.175, hydrogen.Spread.LowerQuartile, 9);
        Assert.Equal(0.325, hydrogen.Spread.UpperQuartile, 9);
        Assert.Equal(["4.9", "4.10"], route.Versions);
        Assert.Empty(report.Routes[0].Versions);
    }

    [Fact]
    public void Report_SpoiledLegs_AreCountedByReasonAndUnnamedOnesListed()
    {
        var report = LedgerLegs.Report(
        [
            Start(),
            Departed(1, 0.9),
            Targeted(2, Station),
            Arrived(3, Station),
            Landed(5, 0.8),
            .. StationToOutpost(10, -0.05),
            Departed(30, 0.9),
            Record(LedgerKinds.SessionEnd, 31),
        ]);

        Assert.Empty(report.Routes);
        Assert.Equal(3, report.Legs.Count);
        Assert.Null(Assert.Single(report.Unnamed).Departure.Name);
        Assert.Equal([(LegSpoiler.RefilledOnTheWay, 1), (LegSpoiler.CutShort, 1)], report.Spoiled);
    }

    [Fact]
    public void Usual_FromThreeLegs_GivesTheMedianTheMostAndWhatWouldBeLeft()
    {
        List<LedgerRecord> records = [Start(), .. StationToOutpost(0, 0.10), .. StationToOutpost(100, 0.30), .. StationToOutpost(200, 0.20)];

        var hydrogen = Assert.Single(LedgerLegs.Usual(records, Ship, Station, Outpost, hydrogenNow: 0.5, quantumNow: null)!);

        Assert.Equal([0.1, 0.2, 0.3], [.. hydrogen.Used.Select(used => Math.Round(used, 9))]);
        Assert.Equal(0.2, hydrogen.Median!.Value, 9);
        Assert.Equal(0.3, hydrogen.Most, 9);

        // 0.5 in the tank less 0.2, and less 0.3.
        Assert.Equal(0.3, hydrogen.LeftAfterMedian!.Value, 9);
        Assert.Equal(0.2, hydrogen.LeftAfterMost!.Value, 9);
    }

    [Fact]
    public void Usual_FromFewerThanThreeLegs_GivesTheLegsAndNoMedian()
    {
        List<LedgerRecord> records = [Start(), .. StationToOutpost(0, 0.10), .. StationToOutpost(100, 0.30)];

        var hydrogen = Assert.Single(LedgerLegs.Usual(records, Ship, Station, Outpost, hydrogenNow: null, quantumNow: null)!);

        Assert.Equal(2, hydrogen.Used.Count);
        Assert.Null(hydrogen.Median);
        Assert.Null(hydrogen.LeftAfterMedian);
        Assert.Null(hydrogen.LeftAfterMost);
        Assert.Equal(0.3, hydrogen.Most, 9);
    }

    [Fact]
    public void Usual_WithNoNameForTheStop_IsNoReading_AndWithNoLegsIsEmpty()
    {
        List<LedgerRecord> records = [Start(), .. StationToOutpost(0, 0.10)];

        Assert.Null(LedgerLegs.Usual(records, Ship, null, Outpost, 0.5, null));
        Assert.Empty(LedgerLegs.Usual(records, Ship, Outpost, Station, 0.5, null)!);
        Assert.Empty(LedgerLegs.Usual(records, "ANVL_Other", Station, Outpost, 0.5, null)!);
    }

    /// <summary>A made-up store's mapping: two entity names of one outpost to its place's key, any other name to itself.</summary>
    private static string OutpostKey(string stop) => stop is "OOC_Outpost_A" or "OOC_Outpost_B" ? "StarMapObject.Outpost" : stop;

    [Fact]
    public void Report_TwoEntityNamesOfOnePlace_MakeOneRoute_WithTheLegsOfBoth()
    {
        List<LedgerRecord> records =
        [
            Start(),
            .. StationToOutpost(0, 0.10, outpost: "OOC_Outpost_A"),
            .. StationToOutpost(100, 0.20, outpost: "OOC_Outpost_B"),
            .. StationToOutpost(200, 0.30, outpost: Site),
        ];

        var merged = LedgerLegs.Report(records, OutpostKey);
        var raw = LedgerLegs.Report(records);

        Assert.Equal(2, merged.Routes.Count);
        var route = merged.Routes.Single(r => r.To != Site);
        Assert.Equal((Station, "OOC_Outpost_A", 2), (route.From, route.To, route.Legs));
        Assert.Equal([0.1, 0.2], [.. Assert.Single(route.Kinds).Used.Select(used => Math.Round(used, 9))]);
        Assert.Equal(1, merged.Routes.Single(r => r.To == Site).Legs);
        Assert.Equal(3, raw.Routes.Count);
        Assert.All(raw.Routes, r => Assert.Equal(1, r.Legs));
    }

    [Fact]
    public void Usual_TwoEntityNamesOfOnePlace_DrawsOnTheLegsOfBoth()
    {
        List<LedgerRecord> records =
        [
            Start(),
            .. StationToOutpost(0, 0.10, outpost: "OOC_Outpost_A"),
            .. StationToOutpost(100, 0.30, outpost: "OOC_Outpost_B"),
            .. StationToOutpost(200, 0.20, outpost: "OOC_Outpost_A"),
        ];

        var merged = Assert.Single(LedgerLegs.Usual(records, Ship, Station, "OOC_Outpost_B", 0.5, null, OutpostKey)!);
        var raw = Assert.Single(LedgerLegs.Usual(records, Ship, Station, "OOC_Outpost_B", 0.5, null)!);

        Assert.Equal(3, merged.Used.Count);
        Assert.Equal(0.2, merged.Median!.Value, 9);
        Assert.Single(raw.Used);
        Assert.Empty(LedgerLegs.Usual(records, Ship, Station, Site, 0.5, null, OutpostKey)!);
    }

    [Fact]
    public void StopAt_IsTheLastArrivalBeforeTheTimeInTheSameSession()
    {
        var later = T0.AddHours(5);
        List<LedgerRecord> records =
        [
            Start(),
            Departed(1, 0.9),
            Targeted(2, Station),
            Arrived(3, Station),
            Landed(5, 0.8),
            Record(LedgerKinds.SessionEnd, 30),
            Start(later),
            Record(LedgerKinds.SessionInGame, 301, session: later),
        ];
        var stopAt = LedgerLegs.StopAt(records);

        Assert.Null(stopAt(At(-1)));
        Assert.Null(stopAt(At(2)));
        Assert.Equal(Station, stopAt(At(3)));
        Assert.Equal(Station, stopAt(At(20)));
        Assert.Null(stopAt(At(302)));
    }

    [Fact]
    public void ByStop_GroupsTheCostsByTheStopsKeyAndKind_TheMostPaidFirst()
    {
        List<LedgerRecord> records =
        [
            Start(),
            Arrived(1, "OOC_Outpost_A"),
            Arrived(20, "OOC_Outpost_B"),
            Arrived(40, Site),
        ];
        List<RunningCostFigure> costs =
        [
            new(At(0.5), Ship, RunningCostKind.Repair, 900, []),
            new(At(5), Ship, RunningCostKind.Repair, 1_000, []),
            new(At(8), Ship, RunningCostKind.Unknown, 2_000, []),
            new(At(22), Ship, RunningCostKind.Repair, 3_000, []),
            new(At(42), Ship, RunningCostKind.Repair, 500, []),
            new(At(43), Ship, RunningCostKind.Fuel, 700, []),
        ];

        var repair = LedgerRunningCosts.ByStop(records, costs, TimeZoneInfo.Utc, LedgerMeasures.AllTime, RunningCostKind.Repair, OutpostKey);
        var any = LedgerRunningCosts.ByStop(records, costs, TimeZoneInfo.Utc, LedgerMeasures.AllTime, null, OutpostKey);

        Assert.Equal([("OOC_Outpost_A", 2, 4_000L), (null, 1, 900L), (Site, 1, 500L)], repair.Select(s => (s.Stop, s.Payments, s.Total)));
        Assert.Equal(2_000, repair[0].Median, 9);
        Assert.Equal(At(22), repair[0].Last);
        Assert.Equal([6_000L, 1_200L, 900L], any.Select(s => s.Total));
        Assert.Empty(LedgerRunningCosts.ByStop(records, costs, TimeZoneInfo.Utc, "2025-12", null, OutpostKey));
        Assert.Equal(3, LedgerRunningCosts.ByStop(records, costs, TimeZoneInfo.Utc, "2026-01", RunningCostKind.Repair).Count(s => s.Stop is not null));
    }

    [Theory]
    [InlineData("LIVE 4.10.0.1", "4.10")]
    [InlineData("PTU 5.0.0.0", "5.0")]
    [InlineData("LIVE build 13220821", null)]
    [InlineData("LIVE", null)]
    [InlineData(null, null)]
    public void VersionOf_KeepsTheMajorAndMinorWithoutTheChannelOrBuild(string? game, string? expected) =>
        Assert.Equal(expected, LedgerLegs.VersionOf(game));

    /// <summary>Each reason has words of its own, kept once for the report and the LLM's tools (#248).</summary>
    [Fact]
    public void Words_EachReasonHasItsOwn()
    {
        var words = Enum.GetValues<LegSpoiler>().Select(reason => reason.Words).ToList();

        Assert.Equal(words.Count, words.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal("a stop with no name", LegSpoiler.Unnamed.Words);
    }
}
