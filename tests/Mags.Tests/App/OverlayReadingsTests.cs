using Mags.App;
using Mags.GameState;
using Mags.Ledger;
using Mags.Protocol;
using Mags.Voice.Speaking;

namespace Mags.Tests.App;

public sealed class OverlayReadingsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private const string Ship = "DRAK_Cutlass_Black";
    private const string Target = "Lorville";

    private static readonly TripKind Tight = new(FuelKind.Hydrogen, 4, 0.30, 0.45, 0.10, -0.05);

    private readonly ManualTime _time = new(T0);
    private TripNow _now = new(Ship, Pilot: true, Stop: "Everus Harbor", Target: Target, Hydrogen: 0.4, Quantum: null);
    private readonly OverlayReadings _readings;

    public OverlayReadingsTests() => _readings = new OverlayReadings(() => _now, _time);

    [Fact]
    public void Now_BeforeAnyInput_IsNoReadingOfEither()
    {
        Assert.Equal([new AppMessage.HydrogenReading(null), new AppMessage.TripFuelReading(null)], _readings.Now());
    }

    [Fact]
    public void Take_MinutesInFlightAsThePilot_SendsTheWholeMinutes()
    {
        Fly();

        var sent = _readings.Take(new HydrogenMinutes(At(1), 23.9));

        Assert.Equal([new AppMessage.HydrogenReading(23)], sent);
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    public void Take_MinutesNotInFlightAsThePilot_SendNothing(bool pilot, bool landed, bool inUniverse)
    {
        _readings.Take(new FlightState(T0, pilot, landed, inUniverse));

        Assert.Empty(_readings.Take(new HydrogenMinutes(At(1), 23)));
    }

    [Fact]
    public void Take_MinutesChangingWithinTheGap_WaitForTheGapOnTheClock()
    {
        Fly();
        _readings.Take(new HydrogenMinutes(At(1), 23));

        // The sample's own time is not the clock the gap is measured on.
        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(_readings.Take(new HydrogenMinutes(At(60), 22.5)));
        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(_readings.Take(new CalloutTick(At(4))));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal([new AppMessage.HydrogenReading(22)], _readings.Take(new CalloutTick(At(5))));
    }

    [Fact]
    public void Take_MinutesWithinTheSameWholeMinute_SendNothing()
    {
        Fly();
        _readings.Take(new HydrogenMinutes(At(1), 23.9));
        _time.Advance(TimeSpan.FromSeconds(10));

        Assert.Empty(_readings.Take(new HydrogenMinutes(At(10), 23.1)));
    }

    [Fact]
    public void Take_TheReadingGoneWithinTheGap_IsSentAtOnce()
    {
        Fly();
        _readings.Take(new HydrogenMinutes(At(1), 23));

        var sent = _readings.Take(new FlightState(At(2), Pilot: true, Landed: true, InUniverse: true));

        Assert.Equal([new AppMessage.HydrogenReading(null)], sent);
        Assert.Equal(new AppMessage.HydrogenReading(null), _readings.Now()[0]);
    }

    [Fact]
    public void Take_MinutesPastTheMost_AreHeldAtTheMost()
    {
        Fly();

        Assert.Equal([new AppMessage.HydrogenReading(OverlayReadings.MostMinutes)], _readings.Take(new HydrogenMinutes(At(1), 1e12)));
    }

    [Fact]
    public void Take_ATripsCheck_SendsEachKindWithTheCalloutsVerdict()
    {
        var sent = _readings.Take(new TripFuel(At(1), Target, [Tight]));

        var kind = Assert.Single(Assert.IsType<AppMessage.TripFuelReading>(Assert.Single(sent)).Kinds!);
        Assert.Equal(new TripFuelKind(FuelName.Hydrogen, 4, 0.30, 0.10, 0.45, -0.05, TripVerdict.Tight), kind);
        Assert.Equal([kind], Assert.IsType<AppMessage.TripFuelReading>(_readings.Now()[1]).Kinds);
    }

    [Fact]
    public void Take_TheSameCheckAgain_SendsNothing()
    {
        _readings.Take(new TripFuel(At(1), Target, [Tight]));

        Assert.Empty(_readings.Take(new TripFuel(At(2), Target, [Tight])));
    }

    [Fact]
    public void Take_ACheckForATargetNoLongerSet_IsDropped()
    {
        _now = _now with { Target = "Area18" };

        Assert.Empty(_readings.Take(new TripFuel(At(1), Target, [Tight])));
    }

    [Theory]
    [InlineData("cleared")]
    [InlineData("changed")]
    [InlineData("seat")]
    [InlineData("ship")]
    public void Take_TheTripsConditionsEnding_SendsNoReading(string change)
    {
        _readings.Take(new TripFuel(At(1), Target, [Tight]));
        Assert.Empty(_readings.Take(new CalloutTick(At(2))));

        _now = change switch
        {
            "cleared" => _now with { Target = null },
            "changed" => _now with { Target = "Area18" },
            "seat" => _now with { Pilot = false },
            _ => _now with { Ship = "RSI_Aurora_MR" },
        };

        Assert.Equal([new AppMessage.TripFuelReading(null)], _readings.Take(new CalloutTick(At(3))));
        Assert.Empty(_readings.Take(new CalloutTick(At(4))));
        Assert.Equal(new AppMessage.TripFuelReading(null), _readings.Now()[1]);
    }

    [Fact]
    public void Targeted_TheSameTargetSetAgain_EndsTheReadingHeld()
    {
        _readings.Take(new TripFuel(At(1), Target, [Tight]));

        Assert.Equal([new AppMessage.TripFuelReading(null)], _readings.Targeted());
        Assert.Empty(_readings.Targeted());
        Assert.Empty(_readings.Take(new CalloutTick(At(2))));
    }

    private void Fly() => _readings.Take(new FlightState(T0, Pilot: true, Landed: false, InUniverse: true));

    private static DateTimeOffset At(int seconds) => T0.AddSeconds(seconds);
}
