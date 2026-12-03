using Quartermaster.GameState;
using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

public sealed class CurrentTripTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly CurrentTrip _trip = new();

    [Fact]
    public void Take_AJumpThenANewTarget_GivesTheStopTheTargetTheShipAndTheFuel()
    {
        _trip.Take(new ShipFacts(Seats.Seated, CrewRoles.Pilot, "DRAK_Cutlass_Black", Landed: false, Power: true, T0));
        _trip.Take(new QuantumTargeted(T0, "Everus Harbor"));
        _trip.Take(new QuantumArrived(T0.AddMinutes(2)));
        _trip.Take(new QuantumTargeted(T0.AddMinutes(10), "Lorville"));
        _trip.Take(new FuelRead(FuelKind.Hydrogen, new Sample(0.6, T0)));
        _trip.Take(new FuelRead(FuelKind.Quantum, new Sample(0.8, T0)));

        Assert.Equal(new TripNow("DRAK_Cutlass_Black", true, "Everus Harbor", "Lorville", 0.6, 0.8, HydrogenSeen: true, QuantumSeen: true), _trip.Now);
    }

    [Fact]
    public void Take_AFuelAtNought_IsNotSeenUntilAboveIt_AndALeftShipIsReadAfresh()
    {
        _trip.Take(new ShipFacts(Seats.Seated, CrewRoles.Pilot, "DRAK_Cutlass_Black", Landed: false, Power: true, T0));
        _trip.Take(new FuelRead(FuelKind.Hydrogen, new Sample(0.6, T0)));
        _trip.Take(new FuelRead(FuelKind.Quantum, new Sample(0, T0)));
        Assert.Equal((true, false), (_trip.Now.HydrogenSeen, _trip.Now.QuantumSeen));

        _trip.Take(new FuelRead(FuelKind.Hydrogen, new Sample(0, T0)));
        Assert.True(_trip.Now.HydrogenSeen);

        _trip.Take(new ShipFacts(Seats.OnFoot, null, null, null, null, T0));
        Assert.False(_trip.Now.HydrogenSeen);
    }

    [Fact]
    public void Take_AnArrival_EndsTheTargetAndMakesItTheStop()
    {
        _trip.Take(new QuantumTargeted(T0, "Lorville"));
        _trip.Take(new QuantumArrived(T0.AddMinutes(2)));

        Assert.Equal(("Lorville", null), (_trip.Now.Stop, _trip.Now.Target));
    }

    [Fact]
    public void Take_ARouteThenAnArrival_KeepsTheStartUntilTheArrival()
    {
        _trip.Take(new QuantumTargeted(T0, "lorville_all-001"));
        _trip.Take(new RouteCalculated(T0, "Port Tressler"));
        Assert.Equal(("Port Tressler", "lorville_all-001"), (_trip.Now.Start, _trip.Now.Target));

        _trip.Take(new RouteCalculated(T0.AddSeconds(5), "Crusader"));
        Assert.Equal("Crusader", _trip.Now.Start);

        _trip.Take(new QuantumArrived(T0.AddMinutes(2)));
        Assert.Equal((null, "lorville_all-001"), (_trip.Now.Start, _trip.Now.Stop));
    }

    [Fact]
    public void Take_AnArrivalThenARoute_KeepsTheStartBesideTheStop()
    {
        _trip.Take(new QuantumTargeted(T0, "lorville_all-001"));
        _trip.Take(new QuantumArrived(T0.AddMinutes(2)));
        _trip.Take(new QuantumTargeted(T0.AddMinutes(10), "port_tressler"));
        _trip.Take(new RouteCalculated(T0.AddMinutes(10), "Lorville"));

        Assert.Equal(("Lorville", "lorville_all-001"), (_trip.Now.Start, _trip.Now.Stop));
    }

    [Fact]
    public void Take_ARouteWhoseStartIsNoName_LeavesNoStart_AndLeavingTheServerForgetsIt()
    {
        _trip.Take(new RouteCalculated(T0, "Port Tressler"));
        _trip.Take(new RouteCalculated(T0.AddSeconds(5), null));
        Assert.Null(_trip.Now.Start);

        _trip.Take(new RouteCalculated(T0.AddSeconds(10), "Port Tressler"));
        _trip.Take(new ServerLeft(T0.AddMinutes(1)));
        Assert.Null(_trip.Now.Start);
    }

    [Fact]
    public void Take_AJurisdictionEntered_IsKeptUntilTheNextAndForgottenWithTheStop()
    {
        _trip.Take(new JurisdictionEntered(T0, "UEE"));
        _trip.Take(new ArmisticeCrossed(Inside: true, T0));
        Assert.Equal("UEE", _trip.Now.Jurisdiction);

        _trip.Take(new JurisdictionEntered(T0.AddMinutes(5), "People's Alliance"));
        Assert.Equal("People's Alliance", _trip.Now.Jurisdiction);

        _trip.Take(new StreamChanged(Up: false));
        Assert.Equal("People's Alliance", _trip.Now.Jurisdiction);

        _trip.Take(new ServerLeft(T0));
        Assert.Null(_trip.Now.Jurisdiction);
    }

    [Fact]
    public void Take_TheFramesLandedFlag_IsTheLandingWhileSeated()
    {
        _trip.Take(new ShipFacts(Seats.Seated, CrewRoles.Pilot, "DRAK_Cutlass_Black", Landed: true, Power: true, T0));
        Assert.True(_trip.Now.Landed);

        _trip.Take(new ShipFacts("ON_FOOT", null, "DRAK_Cutlass_Black", Landed: true, Power: true, T0));
        Assert.False(_trip.Now.Landed);

        _trip.Take(new ShipFacts(Seats.Seated, CrewRoles.Pilot, "DRAK_Cutlass_Black", Landed: true, Power: true, T0));
        _trip.Take(new StreamChanged(Up: false));
        Assert.False(_trip.Now.Landed);
    }

    [Fact]
    public void Take_OnFootOrAsCrew_IsNoShipOrNoPilot()
    {
        _trip.Take(new ShipFacts("ON_FOOT", null, "DRAK_Cutlass_Black", null, null, T0));
        Assert.Null(_trip.Now.Ship);

        _trip.Take(new ShipFacts(Seats.Seated, "GUNNER", "DRAK_Cutlass_Black", null, null, T0));
        Assert.Equal(("DRAK_Cutlass_Black", false), (_trip.Now.Ship, _trip.Now.Pilot));
    }

    [Fact]
    public void Take_LeavingTheServerOrTheStreamEnding_ForgetsWhatItNoLongerKnows()
    {
        _trip.Take(new ShipFacts(Seats.Seated, CrewRoles.Pilot, "DRAK_Cutlass_Black", false, true, T0));
        _trip.Take(new QuantumTargeted(T0, "Lorville"));
        _trip.Take(new FuelRead(FuelKind.Hydrogen, new Sample(0.6, T0)));

        _trip.Take(new StreamChanged(Up: false));
        Assert.Equal(new TripNow(null, false, null, "Lorville", null, null), _trip.Now);

        _trip.Take(new ServerLeft(T0));
        Assert.Equal(new TripNow(null, false, null, null, null, null), _trip.Now);
    }
}
